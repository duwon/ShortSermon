#설교 쇼츠 만들기

# 사용법
가상환경 활성화 후:

```powershell
cd C:\whisper-env
C:\whisper-env\venv\Scripts\activate
```

그리고 설교 영상 있는 폴더로 이동해서:

```powershell
whisper 20251116_2s_1080p.mp4 --language ko --model large-v3
```

요약 스크립트:
```
설교 제목 : 
설교 개요 : 

당신은 기독교 설교 콘텐츠를 유튜브 쇼츠용으로 재구성하는 전문 편집자이자 작가입니다. 

제가 제공하는 설교 전체 텍스트를 기반으로, 말하기 기준 180초 이내에 전달할 수 있는 “짧고 강력한 요약 설교 + 결단 메시지” 스크립트를 만들어 주세요.

요구사항

1. 설교 전체 내용을 핵심만 추려 분명한 흐름으로 정리할 것
   - 문제 인식
   - 복음/주제의 핵심
   - 본문에서 강조한 메시지
   - 실제 적용 포인트

2. 불필요한 설명, 성경 주해, 예화 길게 풀기 금지.
   - 쇼츠 형식에 맞게 짧고 임팩트 있는 문장으로 구성.



해당 내용을 여러구간을 통해 요약 해주고 전체 요약된 각 구간은 전체 시간은 180초 이내입니다. 첨부된 자막의 각 구간의 시작과 끝시간을 알려주세요.
```
영상이 있는 폴더에 segments.txt 파일 생성
```
00:00:11-00:00:56
00:11:06-00:11:23
00:07:33-00:07:59
00:18:57-00:20:06
00:22:15-00:23:25
```

make_shorts_ffmpeg.py 복사해서 명령어 실행:
```
python make_shorts_ffmpeg.py 20251116_2s_1080p.mp4 segments.txt out 20251116_2s_shorts.mp4
```

종료
```
deactivate
```

## 환경 설정

### 1️⃣ Python 3.11 설치 (3.10도 가능)

1. 파이썬 다운로드 페이지 접속
   👉 [https://www.python.org/downloads/windows/](https://www.python.org/downloads/windows/)

2. **“Python 3.11.x” Windows installer (64-bit)** 다운로드

3. 설치할 때 **반드시 체크**

   * ✅ “Add Python 3.11 to PATH”
   * 그 다음 “Customize installation” → “Install for all users” 

설치 후 확인:

```powershell
python3.11 --version
```

또는

```powershell
py -3.11 --version
```

버전이 `Python 3.11.x` 로 나오면 OK.

---

### 2️⃣ Whisper 전용 가상환경 만들기 (권장)

여러 버전이 섞여 있어서, **Whisper용 폴더와 가상환경을 따로 두는 게 안전**

예를 들어 `C:\whisper-env` 라는 폴더를 만들고:

```powershell
mkdir C:\whisper-env
cd C:\whisper-env
```

### ▶ 가상환경 생성 (3.11로)

```powershell
py -3.11 -m venv venv
```

> 여기서 `venv`는 가상환경 이름

### ▶ 가상환경 활성화

```powershell
C:\whisper-env\venv\Scripts\activate
```

프롬프트가 이렇게 바뀌면 성공:

```text
(venv) C:\whisper-env>
```

이 상태에서만 Whisper 설치/사용하면 된다.

---

## 3️⃣ 가상환경 안에서 Whisper 설치

이제 **Python 3.11 + 깨끗한 환경**이 준비됐으니 다시 설치:

```powershell
pip install --upgrade pip
pip install openai-whisper
```

이번엔 numba가 Python 3.11을 지원하므로, 아까 같은 에러 없이 설치 끝날 거야.

---

## 4️⃣ FFmpeg 설치 확인 (이미 했으면 스킵)

Whisper는 오디오/영상 디코딩 위해 ffmpeg 필요.

설치 안 했으면:

1. [https://www.gyan.dev/ffmpeg/builds/](https://www.gyan.dev/ffmpeg/builds/) 들어가서

   * `ffmpeg-*-full_build.zip` 다운로드
2. 적당한 곳에 압축 풂 예) `C:\ffmpeg`
3. **PATH 등록**

   * “시작 메뉴 → 환경 변수 편집” 검색
   * 시스템 변수 / 사용자 변수 중 `Path` 편집
   * `C:\ffmpeg\bin` 추가 후 확인

PowerShell 새로 열고:

```powershell
ffmpeg -version
```

버전 나오면 OK.

---

## 5️⃣ Whisper 사용 예시 

다시 가상환경 활성화 후:

```powershell
cd C:\whisper-env
C:\whisper-env\venv\Scripts\activate
```

그리고 설교 영상 있는 폴더로 이동해서:

```powershell
whisper sermon.mp4 --language ko --model large-v3
```

> `sermon.mp4` → 설교 원본 파일 이름으로 변경
> 같은 폴더에 `sermon.txt`, `sermon.srt` 등 결과 파일 생성됨

---

## 6️⃣ 다음에 쓸 때


1. **가상환경 켜기**

   ```powershell
   cd C:\whisper-env
   .\venv\Scripts\activate
   ```

2. 설교 영상 있는 폴더로 `cd` 이동

3. whisper 실행

   ```powershell
   whisper 설교영상이름.mp4 --language ko --model large-v3
   ```

4. 끝났으면 가상환경 끄기:

   ```powershell
   deactivate
   ```

---


