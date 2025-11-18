using System;
using System.IO;
using System.Windows.Forms;
using ScriptPortal.Vegas;

public class EntryPoint
{
    /// <summary>
    /// 쇼츠 구간이 들어 있는 텍스트 파일을 선택해서
    /// "HH:MM:SS-HH:MM:SS" 형식의 줄들만 배열로 반환.
    /// </summary>
    private string[] LoadSegmentsFromFile()
    {
        using (OpenFileDialog ofd = new OpenFileDialog())
        {
            ofd.Title = "쇼츠 구간 텍스트 파일 선택";
            ofd.Filter = "Text Files (*.txt)|*.txt|All Files (*.*)|*.*";
            ofd.CheckFileExists = true;

            if (ofd.ShowDialog() != DialogResult.OK)
            {
                return null; // 사용자가 취소
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(ofd.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "파일을 읽는 중 오류가 발생했습니다:\n" + ex.Message,
                    "AutoShorts",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
                return null;
            }

            var list = new System.Collections.Generic.List<string>();

            foreach (string raw in lines)
            {
                string line = raw.Trim();

                if (string.IsNullOrEmpty(line))
                    continue; // 빈 줄

                if (line.StartsWith("#"))
                    continue; // 주석

                if (!line.Contains("-"))
                    continue; // 구간 형식 아님

                list.Add(line);
            }

            return list.ToArray();
        }
    }
    public void FromVegas(Vegas vegas)
    {
        // 1) 쇼츠로 사용할 구간들 (HH:MM:SS-HH:MM:SS 형식)
        //    👉 여기만 나중에 네가 원하는 구간으로 수정해서 쓰면 됨
        // string[] segments = {
        //     "00:00:00-00:00:30",
        //     "00:12:14-00:13:40",
        //     "00:21:30-00:22:50",
        //     "00:30:00-00:31:10",
        // };

        // 1) 쇼츠로 사용할 구간들 (HH:MM:SS-HH:MM:SS 형식)
        //    👉 이제는 외부 텍스트 파일에서 읽어옴
        string[] segments = LoadSegmentsFromFile();
        if (segments == null || segments.Length == 0)
        {
            MessageBox.Show(
                "쇼츠 구간 리스트를 불러오지 못했습니다.\n" +
                "텍스트 파일을 확인해주세요.",
                "AutoShorts",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
            return;
        }

        // 크로스페이드 길이 (1초)
        Timecode fadeDuration = Timecode.FromSeconds(1.0);

        // =========================================================
        // 2) 소스 비디오 이벤트 찾기 (첫 번째 VideoTrack의 첫 VideoEvent)
        // =========================================================
        VideoEvent srcVideoEvent = null;

        foreach (Track track in vegas.Project.Tracks)
        {
            VideoTrack vtrack = track as VideoTrack;
            if (vtrack == null)
                continue;

            if (vtrack.Events.Count == 0)
                continue;

            srcVideoEvent = vtrack.Events[0] as VideoEvent;
            if (srcVideoEvent != null)
                break;
        }

        if (srcVideoEvent == null)
        {
            MessageBox.Show(
                "타임라인에서 소스 비디오 이벤트를 찾지 못했습니다.\n\n" +
                "▶ 먼저 설교 원본 영상을 비디오 트랙에 올려두고 다시 실행해 주세요.",
                "AutoShorts",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
            return;
        }

        if (srcVideoEvent.ActiveTake == null)
        {
            MessageBox.Show("소스 비디오 이벤트에 ActiveTake가 없습니다.", "AutoShorts");
            return;
        }

        Take srcVideoTake = srcVideoEvent.ActiveTake;
        MediaStream srcVideoStream = srcVideoTake.MediaStream;
        Media videoMedia = srcVideoTake.Media;

        if (srcVideoStream == null || videoMedia == null)
        {
            MessageBox.Show("소스 비디오 스트림 또는 Media를 찾을 수 없습니다.", "AutoShorts");
            return;
        }

        Timecode videoMediaLength = videoMedia.Length;
        Timecode videoOffsetInMedia = srcVideoTake.Offset;  // 원래 이벤트가 미디어에서 시작한 위치

        // =========================================================
        // 3) 소스 오디오 이벤트 찾기 (같은 Media를 사용하는 AudioEvent)
        // =========================================================
        AudioEvent srcAudioEvent = null;
        AudioTrack srcAudioTrack = null;
        Take srcAudioTake = null;
        MediaStream srcAudioStream = null;
        Media audioMedia = null;
        Timecode audioMediaLength = new Timecode(0);
        Timecode audioOffsetInMedia = new Timecode(0);

        foreach (Track track in vegas.Project.Tracks)
        {
            AudioTrack atrack = track as AudioTrack;
            if (atrack == null)
                continue;

            foreach (TrackEvent te in atrack.Events)
            {
                AudioEvent aev = te as AudioEvent;
                if (aev == null || aev.ActiveTake == null)
                    continue;

                Take t = aev.ActiveTake;
                Media m = t.Media;
                if (m == null)
                    continue;

                if (Object.ReferenceEquals(m, videoMedia) ||
                    String.Equals(m.FilePath, videoMedia.FilePath, StringComparison.OrdinalIgnoreCase))
                {
                    srcAudioEvent = aev;
                    srcAudioTrack = atrack;
                    srcAudioTake = t;
                    srcAudioStream = t.MediaStream;
                    audioMedia = m;
                    audioMediaLength = m.Length;
                    audioOffsetInMedia = t.Offset;
                    break;
                }
            }

            if (srcAudioEvent != null)
                break;
        }

        bool hasAudio = (srcAudioEvent != null && srcAudioTake != null && srcAudioStream != null && audioMedia != null);

        // =========================================================
        // 4) 결과를 넣을 새 트랙들 만들기
        // =========================================================
        VideoTrack outVideoTrack = vegas.Project.AddVideoTrack();
        outVideoTrack.Name = "AutoShorts_Video";

        AudioTrack outAudioTrack = null;
        if (hasAudio)
        {
            outAudioTrack = vegas.Project.AddAudioTrack();
            outAudioTrack.Name = "AutoShorts_Audio";
        }

        // 결과 타임라인에서의 기준 위치 (논리적 클립 시작 기준)
        Timecode outPos = new Timecode(0);
        bool isFirst = true;

        // =========================================================
        // 5) 각 구간별로 비디오/오디오 이벤트 만들기 + 1초 크로스페이드
        // =========================================================
        foreach (string seg in segments)
        {
            if (string.IsNullOrWhiteSpace(seg))
                continue;

            string[] parts = seg.Split('-');
            if (parts.Length != 2)
                continue;

            Timecode segStart = ParseHmsToTimecode(parts[0]);
            Timecode segEnd = ParseHmsToTimecode(parts[1]);

            if (segEnd <= segStart)
                continue;

            Timecode length = segEnd - segStart;
            if (length.ToMilliseconds() <= 0)
                continue;

            // 기본 1초 페이드
            Timecode usedFade = fadeDuration;

            // length가 너무 짧으면 페이드 길이를 줄여야 함
            double fadeMs = fadeDuration.ToMilliseconds();
            double lenMs = length.ToMilliseconds();

            // 클립 전체 길이가 fade*2보다 짧다면
            if (lenMs <= fadeMs * 2.0)
            {
                // 클립 길이의 절반만큼 페이드 주기
                usedFade = Timecode.FromMilliseconds(lenMs / 2.0);
            }

            // ----- 비디오 쪽 범위 체크 -----
            Timecode videoStartInMedia = videoOffsetInMedia + segStart;
            if (videoStartInMedia >= videoMediaLength)
                continue;

            Timecode maxVideoLength = videoMediaLength - videoStartInMedia;
            if (length > maxVideoLength)
                length = maxVideoLength;

            if (length.ToMilliseconds() <= 0)
                continue;

            // 오디오도 있으면 길이 맞춰주기 위해 따로 체크
            Timecode audioStartInMedia = new Timecode(0);
            Timecode effectiveLength = length;

            if (hasAudio)
            {
                audioStartInMedia = audioOffsetInMedia + segStart;
                if (audioStartInMedia < audioMediaLength)
                {
                    Timecode maxAudioLength = audioMediaLength - audioStartInMedia;
                    if (effectiveLength > maxAudioLength)
                        effectiveLength = maxAudioLength;
                }
            }

            if (effectiveLength.ToMilliseconds() <= 0)
                continue;

            // ======== 타임라인 상의 실제 이벤트 시작 위치 계산 =========
            // 첫 번째 클립은 outPos에서 시작
            // 두 번째 이후 클립은 이전 클립과 usedFade만큼 겹치도록 시작 시점을 앞당김
            Timecode eventStartPos = outPos;
            if (!isFirst)
            {
                eventStartPos = outPos - usedFade;  // 이전 클립과 usedFade 길이만큼 겹침
            }

            // ================= 비디오 이벤트 생성 =================
            VideoEvent newVEvent = outVideoTrack.AddVideoEvent(eventStartPos, effectiveLength);

            Take newVTake = newVEvent.AddTake(srcVideoStream);
            newVTake.Offset = videoStartInMedia;

            // 페이드 설정 (FAQ: FadeIn/FadeOut.Length 사용) 
            if (isFirst)
            {
                // 첫 클립: 시작만 부드럽게 하고 싶으면 여기서 FadeIn 설정
                newVEvent.FadeIn.Length = usedFade;
            }
            else
            {
                // 이후 클립: 앞쪽은 항상 페이드인
                newVEvent.FadeIn.Length = usedFade;
            }
            // 모든 클립 끝은 페이드아웃
            newVEvent.FadeOut.Length = usedFade;

            // ================= 오디오 이벤트 생성 (있는 경우) =================
            if (hasAudio && outAudioTrack != null && srcAudioStream != null)
            {
                AudioEvent newAEvent = outAudioTrack.AddAudioEvent(eventStartPos, effectiveLength);
                Take newATake = newAEvent.AddTake(srcAudioStream);
                newATake.Offset = audioStartInMedia;

                newAEvent.FadeIn.Length = usedFade;
                newAEvent.FadeOut.Length = usedFade;
            }

            // 다음 기준 위치:
            // 논리적으로는 이번 길이만큼 뒤로 가되,
            // 실제 시작은 다음에서 usedFade만큼 당겨서 겹치게 됨.
            outPos += effectiveLength;
            isFirst = false;
        }

        MessageBox.Show("AutoShorts_Video / AutoShorts_Audio 트랙 생성 완료!\n(클립 간 약 1초 크로스페이드 적용)", "AutoShorts");
    }

    /// <summary>
    /// "HH:MM:SS" 문자열을 Timecode로 변환
    /// </summary>
    private Timecode ParseHmsToTimecode(string hms)
    {
        string[] tokens = hms.Trim().Split(':');
        if (tokens.Length != 3)
            return new Timecode(0);

        int h = 0, m = 0, s = 0;
        int.TryParse(tokens[0], out h);
        int.TryParse(tokens[1], out m);
        int.TryParse(tokens[2], out s);

        double totalSeconds = h * 3600 + m * 60 + s;
        return Timecode.FromSeconds(totalSeconds);
    }
}
