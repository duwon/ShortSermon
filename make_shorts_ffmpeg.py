import os
import sys
import subprocess
from typing import List, Tuple

# 필요하면 ffmpeg / ffprobe 절대경로로 변경
FFMPEG_BIN = "ffmpeg"
FFPROBE_BIN = "ffprobe"


# ---------------------- 공통 유틸 ----------------------

def run_cmd(cmd: list):
    """서브프로세스로 명령 실행 + 에러 체크"""
    print(">>", " ".join(cmd))
    res = subprocess.run(cmd)
    if res.returncode != 0:
        raise RuntimeError(f"명령 실행 실패 (returncode={res.returncode})")


def get_duration(video_path: str) -> float:
    """ffprobe로 영상 길이(초)를 읽어온다."""
    cmd = [
        FFPROBE_BIN,
        "-v", "error",
        "-select_streams", "v:0",
        "-show_entries", "format=duration",
        "-of", "default=noprint_wrappers=1:nokey=1",
        video_path,
    ]
    result = subprocess.run(cmd, capture_output=True, text=True)
    if result.returncode != 0:
        raise RuntimeError(f"ffprobe 실행 실패: {video_path}")
    try:
        return float(result.stdout.strip())
    except ValueError:
        raise RuntimeError(f"ffprobe 결과 파싱 실패: {result.stdout}")


# ---------------------- segments.txt 파싱 ----------------------

def parse_segments_file(path: str) -> List[Tuple[str, str]]:
    """segments.txt 에서 (start, end) 리스트를 읽어온다."""
    segments: List[Tuple[str, str]] = []

    with open(path, "r", encoding="utf-8") as f:
        for line in f:
            raw = line.strip()
            if not raw:
                continue
            if raw.startswith("#"):
                continue
            if "-" not in raw:
                continue

            start, end = raw.split("-", 1)
            start = start.strip()
            end = end.strip()
            if not start or not end:
                continue

            segments.append((start, end))

    return segments


# ---------------------- 구간별 자르기 ----------------------

def cut_segments_with_ffmpeg(
    input_video: str,
    segments: List[Tuple[str, str]],
    out_dir: str,
) -> List[str]:
    """
    ffmpeg를 사용해 각 구간별로 클립을 자른다.
    - 입력: 원본 mp4, (start, end) 리스트
    - 출력: 잘라낸 파일 경로 리스트
    """
    os.makedirs(out_dir, exist_ok=True)
    out_files: List[str] = []

    for idx, (start, end) in enumerate(segments, start=1):
        out_name = f"part_{idx:02d}.mp4"
        out_path = os.path.join(out_dir, out_name)

        # -ss start -to end -c copy: 재인코딩 없이 잘라내기 (빠르고 품질 그대로)
        cmd = [
            FFMPEG_BIN,
            "-y",
            "-ss", start,
            "-to", end,
            "-i", input_video,
            "-c", "copy",
            out_path,
        ]
        run_cmd(cmd)
        out_files.append(out_path)

    return out_files

# ---------------------- 가로 → 세로(1080x1920) 변환 ----------------------

def convert_to_vertical(input_path: str, output_path: str):
    """
    1920x1080 가로 영상을 1080x1920 세로형으로 변환.
    - 원본 비율(16:9)을 유지하면서 높이를 1920으로 스케일한 후
    - 좌우를 잘라서 가운데 1080x1920만 남긴다.

    필터: scale=-1:1920, crop=1080:1920:(in_w-1080)/2:(in_h-1920)/2
    (in_h는 1920이므로 y는 0이 됨)
    """

    vf_filter = "scale=-1:1920,crop=1080:1920:(in_w-1080)/2:(in_h-1920)/2"

    cmd = [
        FFMPEG_BIN,
        "-y",
        "-i", input_path,
        "-vf", vf_filter,
        "-c:v", "libx264",
        "-preset", "fast",
        "-crf", "18",       # 화질 조절 (숫자 낮을수록 고화질)
        "-c:a", "copy",
        output_path,
    ]
    run_cmd(cmd)

# ---------------------- 크로스페이드 결합 ----------------------

def crossfade_two_videos(video_a: str, video_b: str, output: str, fade_duration: float = 1.0):
    """
    ffmpeg의 xfade + acrossfade를 사용하여 두 영상을 crossfade로 합치는 기능.
    offset은 첫 번째 영상의 (duration - fade_duration)로 설정.
    """
    dur_a = get_duration(video_a)
    # 페이드 시작 시점: 첫 영상 끝에서 fade_duration만큼 앞
    offset = max(dur_a - fade_duration, 0.0)

    filter_complex = (
        f"[0:v][1:v]xfade=transition=fade:duration={fade_duration}:offset={offset}[v];"
        f"[0:a][1:a]acrossfade=d={fade_duration}[a]"
    )

    cmd = [
        FFMPEG_BIN,
        "-y",
        "-i", video_a,
        "-i", video_b,
        "-filter_complex", filter_complex,
        "-map", "[v]",
        "-map", "[a]",
        "-c:v", "libx264",
        "-c:a", "aac",
        "-preset", "fast",
        "-movflags", "+faststart",
        output,
    ]
    run_cmd(cmd)


def crossfade_chain(parts: List[str], final_output: str, fade_duration: float = 1.0):
    """
    part_01, part_02, part_03 ... 을 차례로 crossfade 결합하여 최종 영상 생성.

    예:
        merged_temp_01 = part_01 + part_02
        merged_temp_02 = merged_temp_01 + part_03
        ...
        마지막 결과를 final_output으로 저장.
    """
    if not parts:
        print("[ERROR] parts 리스트가 비어 있음.")
        return

    if len(parts) == 1:
        print("[INFO] 영상이 하나뿐이라 그대로 복사함:", parts[0])
        cmd = [FFMPEG_BIN, "-y", "-i", parts[0], "-c", "copy", final_output]
        run_cmd(cmd)
        return

    # 1) 첫 두 개를 먼저 합침
    temp_output = os.path.abspath("merged_temp_01.mp4")
    crossfade_two_videos(parts[0], parts[1], temp_output, fade_duration)

    # 2) 나머지 파트들을 하나씩 합쳐 나감
    count = 2
    for next_part in parts[2:]:
        next_temp = os.path.abspath(f"merged_temp_{count:02d}.mp4")
        crossfade_two_videos(temp_output, next_part, next_temp, fade_duration)

        # 이전 임시 파일 삭제
        try:
            os.remove(temp_output)
        except OSError:
            pass

        temp_output = next_temp
        count += 1

    # 3) 최종 이름으로 저장 (단순 copy)
    cmd = [FFMPEG_BIN, "-y", "-i", temp_output, "-c", "copy", final_output]
    run_cmd(cmd)

    try:
        os.remove(temp_output)
    except OSError:
        pass

    print("[INFO] 크로스페이드 최종 결과:", final_output)


# ---------------------- main ----------------------

def main():
    if len(sys.argv) < 5:
        print("사용법:")
        print("  python make_shorts_ffmpeg.py <input_video.mp4> <segments.txt> <output_dir> <final_output.mp4>")
        print("")
        print("예시:")
        print("  python make_shorts_ffmpeg.py 20220925_2s_1080p.mp4 segments.txt out 20220925_2s_shorts_xfade.mp4")
        sys.exit(1)

    input_video = sys.argv[1]
    segments_path = sys.argv[2]
    out_dir = sys.argv[3]
    final_output = sys.argv[4]

    if not os.path.exists(input_video):
        print(f"[ERROR] 입력 영상 파일을 찾을 수 없습니다: {input_video}")
        sys.exit(1)

    if not os.path.exists(segments_path):
        print(f"[ERROR] segments.txt 파일을 찾을 수 없습니다: {segments_path}")
        sys.exit(1)

    segments = parse_segments_file(segments_path)
    if not segments:
        print(f"[ERROR] segments.txt 에서 유효한 구간을 찾지 못했습니다: {segments_path}")
        sys.exit(1)

    print(f"[INFO] 구간 개수: {len(segments)}")
    for i, (s, e) in enumerate(segments, start=1):
        print(f"  {i}: {s} -> {e}")

    # 1) 구간별로 잘라서 out_dir/part_XX.mp4 생성
    part_files = cut_segments_with_ffmpeg(input_video, segments, out_dir)

    # 2) 각 파트를 세로형(1080x1920)으로 변환
    vertical_parts: List[str] = []
    for part in part_files:
        base = os.path.splitext(os.path.basename(part))[0]      # part_01
        vpath = os.path.join(out_dir, base + "_v.mp4")          # part_01_v.mp4
        convert_to_vertical(part, vpath)
        vertical_parts.append(vpath)

    # 3) 세로형 파트들을 1초 크로스페이드로 결합
    crossfade_chain(vertical_parts, final_output, fade_duration=1.0)


if __name__ == "__main__":
    main()
