# 소드 x 스태프 도우미

> **쓰기 전에 꼭 읽어 주세요**
>
> 이 프로그램은 게임 회사와 아무 관계가 없는 **비공식 도구**예요.
> 매크로 · 자동 조작은 게임 운영 정책에 어긋날 수 있고, **계정 제재(이용 정지 포함)를 받을 수 있어요.**
> 쓸지 말지는 스스로 정해 주세요. 쓰다가 생기는 일은 쓰는 사람 책임이에요.

에뮬레이터에서 하는 「소드 x 스태프」 의 반복 작업을 돕는 윈도우 프로그램이에요.

## 지금 어디까지 됐나요

`0.0.x` 는 **설치와 업데이트만** 들어 있어요. 던전 · 일일 숙제 기능은 아직 없어요.

| 단계 | 내용 | 상태 |
|---|---|---|
| 1 | 설치 파일 · 새 버전 알림 · 버튼 하나로 업데이트 | 지금 여기 |
| 2 | 화면 알아보기 · 누르기 (속 부품) | 다음 |
| 3 | 던전 매크로 | |
| 4 | 창 (설정 · 기록) | |
| 5 | 에뮬레이터 해상도 점검 · 맞추기 | |
| 6 | 일일 숙제 | |

먼저 만든 PowerShell 판은 [sxs-macro](https://github.com/nabomhalang/sxs-macro) 에 있어요.

## 설치

1. [Releases](https://github.com/nabomhalang/sxs-helper/releases/latest) 에서 `SxsHelper-win-Setup.exe` 를 받아요.
2. 실행하면 바로 깔리고 앱이 켜져요.

- 윈도우 10 · 11 (64비트)
- 관리자 권한이 필요 없어요. .NET 도 따로 깔지 않아도 돼요 (설치 파일 안에 들어 있어요).
- 깔리는 곳은 `%LocalAppData%\SxsHelper` 이고, 바탕 화면과 시작 메뉴에 **Sword x Staff Helper** 라는 바로가기가 생겨요.

설치 없이 써 보려면 `SxsHelper-win-Portable.zip` 을 받아 아무 폴더에나 풀고 그 안의 `Sword x Staff Helper.exe` 를 켜면 돼요.

### 「Windows의 PC 보호」 창이 뜰 때

아직 코드 서명(돈을 내고 받는 인증서)이 없어서, 처음 실행할 때 윈도우가 파란 경고 창을 띄워요.
받은 곳이 위의 Releases 가 맞다면 **「추가 정보」 → 「실행」** 을 누르면 돼요.
다른 곳에서 받은 파일이라면 실행하지 마세요.

## 업데이트

- 앱을 켤 때 새 버전이 있으면 **알림 창**이 떠요. 바뀐 점을 읽고 「지금 업데이트」 를 누르면 받아서 바꿔 끼우고 다시 켜져요.
- 누르기 전에는 아무것도 내려받지 않아요. 「나중에」 를 누르면 그대로 쓰다가, 「업데이트 보기」 로 다시 열 수 있어요.
- 켤 때 확인하는 것이 싫으면 창에서 「켤 때 새 버전 확인하기」 를 끄면 돼요. 그러면 「업데이트 확인」 을 눌렀을 때만 확인해요.
- 새 버전은 이 저장소의 Releases 에서만 찾아요. 그 밖의 곳으로는 아무것도 보내지 않아요.
- 바로 앞 버전에서 올라올 때는 바뀐 부분만 받아요 (보통 1 MB 안쪽). 사이가 이어지지 않으면 전체(약 70 MB)를 받아요. 알림 창에 적힌 크기가 실제로 받는 크기예요.

## 설정이 저장되는 곳

`%AppData%\SxsHelper\settings.json`

프로그램 폴더 밖에 따로 두어서 업데이트해도, 프로그램을 지워도 그대로 남아요.

## 지우기

윈도우 **설정 → 앱 → 설치된 앱** 에서 「Sword x Staff Helper」 를 제거해요.
설정까지 지우려면 `%AppData%\SxsHelper` 폴더도 지워 주세요.

## 소스에서 빌드하기

[.NET 10 SDK](https://dotnet.microsoft.com/download) 가 있어야 해요.

```
dotnet test                          # 시험 (윈도우 · 리눅스 · 맥 어디서나)
dotnet run --project src/Sxs.App     # 창 켜기 (윈도우에서만)
```

소스에서 바로 켠 것은 「설치한 앱」 이 아니어서 업데이트를 확인하지 않아요.

| 폴더 | 내용 |
|---|---|
| `src/Sxs.Core` | 창과 상관없는 속 부품 (설정 저장 · 업데이트 흐름). 시험은 여기를 봐요 |
| `src/Sxs.App` | 창 (WPF) 과 Velopack 연결 |
| `tests/Sxs.Tests` | 시험 |
| `release-notes/` | 버전마다 바뀐 점. 업데이트 알림 창에 그대로 보여요 |
| `assets/` · `tools/` | 아이콘 · 아이콘을 그리는 스크립트 · 설치부터 업데이트까지 통째로 해 보는 시험 (`e2e-update.ps1`) |

### 창 없이 점검하기

```
SxsHelper.exe --version
SxsHelper.exe --info                         # 버전 · 설치 여부 · 설정 폴더
SxsHelper.exe --check-update                 # 새 버전이 있는지만 확인
SxsHelper.exe --render shot.png --state offer --scale 2   # 창을 그림으로 뽑기 (화면에는 안 떠요)
```

결과는 `--out 파일` 을 붙이면 그 파일에 적혀요.
`--state` 에는 `start` · `uptodate` · `checkfailed` · `offer` · `downloading` · `waiting` · `applying` · `failed` · `updated` 를 쓸 수 있어요.

### 새 버전 내는 법

1. `release-notes/1.2.3.md` 에 바뀐 점을 적어요 (목록 몇 줄).
2. `v1.2.3` 태그를 올려요.
3. GitHub Actions 가 시험 → 묶기 → `Setup.exe` · 업데이트 묶음 만들기 → Releases 올리기까지 해요.
4. Actions 의 **e2e-update** 를 손으로 돌려요 (`from` 에 바로 앞 버전). 깨끗한 윈도우에서 앞 버전을 깔고 → 알림 창 → 「지금 업데이트」 → 새 버전으로 다시 켜지는지 → 지우면 설정만 남는지까지 보고, 화면 그림을 남겨요.

묶음에 쓰는 표시 이름(바로가기 이름)은 영어만 써요. 한글이면 바뀐 부분만 담는 묶음을 만들 때 실패해요.

## 라이선스

- 이 저장소의 코드: [MIT](LICENSE)
- 글꼴 [Pretendard](https://github.com/orioncactus/pretendard): SIL Open Font License 1.1 (`src/Sxs.App/Fonts/LICENSE.txt`)
- 설치 · 업데이트: [Velopack](https://github.com/velopack/velopack) (MIT)

「소드 x 스태프」 와 그 이름 · 그림은 게임 회사의 것이에요. 이 저장소에는 게임 그림이 들어 있지 않아요.
