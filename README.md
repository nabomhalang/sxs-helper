# 소드 x 스태프 도우미

> **쓰기 전에 꼭 읽어 주세요**
>
> 이 프로그램은 게임 회사와 아무 관계가 없는 **비공식 도구**예요.
> 매크로 · 자동 조작은 게임 운영 정책에 어긋날 수 있고, **계정 제재(이용 정지 포함)를 받을 수 있어요.**
> 쓸지 말지는 스스로 정해 주세요. 쓰다가 생기는 일은 쓰는 사람 책임이에요.

에뮬레이터에서 하는 「소드 x 스태프」 의 반복 작업을 돕는 윈도우 프로그램이에요.

## 지금 어디까지 됐나요

`0.1.0` 부터 창에 **던전 매크로**가 들어 있어요 (LD플레이어 9). `0.0.x` 는 설치와 업데이트만 있던 버전이에요.
블랙리스트 · 일일 숙제 · 다른 에뮬레이터는 아직 없어요.

| 단계 | 내용 | 상태 |
|---|---|---|
| 1 | 설치 파일 · 새 버전 알림 · 버튼 하나로 업데이트 | 됨 |
| 2 | 화면 알아보기 · 누르기 (속 부품) | 부품은 다 옮김 — 실제 에뮬레이터에서 찍기 · 누르기를 확인하는 일이 남았어요 |
| 3 | 던전 매크로 | 됨 — 화면을 보고 무엇을 누를지 정하는 몸통을 옮겼고, 저장 화면으로 돌린 기록이 PowerShell 판과 같아요. 명령줄(`sxs-cli live`)로 LD플레이어에서 한 바퀴(매칭 → 수락 → 준비 → 투표 → 결과 · 따봉 → 나가기)를 실제로 돌려 봤어요 |
| 4 | 창 (설정 · 기록) | 한 조각씩 넣는 중 — `0.1.0` 던전 화면(고르기 · 시작 · 멈추기 · 기록)과 설정 화면, `0.2.0` 블랙리스트 · 최근 만난 사람, `0.3.0` PowerShell 판 설정 · 블랙리스트 가져오기. 남은 것: 일일 숙제 · 화면 지도 화면, MuMu · 블루스택 고르기 |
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
- 켤 때 확인하는 것이 싫으면 창의 **설정** 화면에서 「켤 때 새 버전 확인하기」 를 끄면 돼요. 그러면 「업데이트 확인」 을 눌렀을 때만 확인해요.
- 새 버전은 이 저장소의 Releases 에서만 찾아요. 그 밖의 곳으로는 아무것도 보내지 않아요.
- 바로 앞 버전에서 올라올 때는 바뀐 부분만 받아요 (보통 1 MB 안쪽). 사이가 이어지지 않으면 전체(약 70 MB)를 받아요. 알림 창에 적힌 크기가 실제로 받는 크기예요.

## 던전 매크로

일일 던전을 매칭 → 수락 → 준비 → 로비 투표 → 결과(따봉) → 나가기 순서로 되풀이해요.

1. **LD플레이어 9** 에서 게임을 켜요. 찍힌 화면이 세로 900 x 1600 이어야 해요 (LD플레이어 해상도 1600 x 900 · 240 dpi 에서 확인했어요). 크기가 다르면 시작하지 않고 까닭을 알려 줘요.
2. 도우미 창 왼쪽의 **던전** 에서 던전 · 난이도 · 시간 제한 · 바퀴 제한을 골라요.
3. 게임을 저택 · 노트 · 일일 던전 화면 중 아무 데나 두고 **시작하기** 를 눌러요. 던전 화면까지는 스스로 찾아가요.
4. **멈추기** 를 누르면 하던 동작만 끝내고 멈춰요. 창을 닫으면 매크로도 바로 멈춰요.

**지금 화면 확인** 은 아무것도 누르지 않고, 에뮬레이터가 보이는지와 지금 화면이 무엇으로 보이는지만 알려 줘요.

| 스위치 | 하는 일 | 처음 값 |
|---|---|---|
| 중간중간 쉬기 | 5~11바퀴마다 2~8분 쉬어요 | 켜짐 |
| 마지막에 따봉 주기 | 결과 화면에서 같이 한 사람들에게 따봉을 눌러요 | 켜짐 |
| 파트너 매칭도 수락 | 사람이 적을 때 뜨는 파트너 매칭을 받아요. 끄면 거절해요 | 켜짐 |
| 결과에서 보상 받기 | 횟수가 남았으면 「보상 수령 → 확인」 을 눌러요 (횟수를 한 번 써요). 확인 창은 글자를 읽어서 그 창이 맞을 때만 눌러요. 윈도우에 한국어 글자 읽기가 없으면 꺼진 것으로 돌아요 | **꺼짐** |

- LD플레이어를 `C:\LDPlayer\LDPlayer9` 가 아닌 곳에 깔았으면 **설정 → 폴더 고르기** 에서 `ld.exe` 가 있는 폴더를 골라 주세요.
- 매크로가 도는 중에 새 버전이 나오면 받아만 두고, 매크로가 끝난 뒤에 바꿔 끼워요.
- 구매 · 임대 · 기부 단추는 누르지 않아요.

### 블랙리스트

던전 화면 아래 **블랙리스트** 를 누르면 들어가요. 매크로가 도는 중에도 고칠 수 있고, 다음 매칭부터 바로 적용돼요.

- 수락 화면에서 같이 잡힌 사람 중 블랙리스트에 있는 사람이 있으면 **수락 대신 거절해요.**
- **최근 만난 사람**: 매크로가 수락 화면에서 본 사람이 40명까지 쌓여요. 「차단」 을 누르면 그 사람의 **이름 그림째로** 넣어서, 글자를 잘못 읽은 사람도 정확히 잡아요.
- **이름으로 추가**: 게임에 보이는 이름을 그대로 적어요. 글자 읽기가 한 글자쯤 틀려도 잡아요. 윈도우에 한국어 글자 읽기가 없으면 이름으로 넣은 사람은 못 잡고, 이름 그림으로 넣은 사람만 잡아요.
- PowerShell 판에서 쓰던 블랙리스트는 아래 「PowerShell 판에서 옮겨 오기」 로 가져와요.
- 블랙리스트 · 최근 만난 사람(닉네임 · 이름 그림)은 이 PC 에만 저장돼요. 어디로도 보내지 않아요.

### PowerShell 판에서 옮겨 오기

설정 → 「옛 판에서 가져오기」 → **폴더 고르기** 에서 옛 매크로 폴더(`gui.ps1` 이 있는 곳)를 골라요. 매크로가 멈춰 있을 때만 눌려요.

| 옛 판 파일 | 가져오는 것 |
|---|---|
| `gui-settings.json` | 던전 · 난이도 · 시간 제한 · 바퀴 제한(「직접」 포함) · 쉬기 · 따봉 · 파트너 · 보상 받기. 새 판에 없는 던전 · 값은 그대로 두고 까닭을 알려 줘요. MuMu · 블루스택이었으면 새 판은 아직 LD플레이어만 된다고 알려 줘요 |
| `blacklist.json` · `blacklist\` | 차단한 사람과 이름 그림. 이미 있는 사람은 건너뛰어요 |

- 옛 폴더는 읽기만 하고 그대로 둬요. 둘 중 하나만 있어도 있는 것만 가져와요.
- 일일 숙제 칸과 「최근 만난 사람」 은 가져오지 않아요 (일일 숙제는 숙제가 들어오면).

### 확인한 것과 아직 못 한 것

| 무엇 | 어떻게 확인했나요 |
|---|---|
| 화면 찾아가기 · 한 바퀴 (매칭 → 수락 → 준비 → 투표 → 결과 · 따봉 → 나가기) | 같은 몸통을 명령줄로 LD플레이어에서 실제로 돌려 봤어요 |
| 창에서 켜기 | 설치 묶음 그대로 「누르지 않고 보기만」 돌려서 에뮬레이터 찾기 · 화면 찍기 · 화면 알아보기까지 봤어요. **창의 「시작하기」 로 실제로 누르며 도는 것은 만든 쪽에서 아직 끝까지 지켜보지 못했어요** |
| 쉬기 · 파트너 매칭 거절 · 보상 받기 · 오래 돌리기 | 저장해 둔 화면으로만 확인했어요 (PowerShell 판과 같은 기록). 실제 게임에서는 아직이에요 |
| 블랙리스트로 거절 · 최근 만난 사람 쌓기 | 저장해 둔 화면으로만 확인했어요 (PowerShell 판과 같은 장부). **실제 게임에서 블랙리스트에 있는 사람을 만나 거절하는 것은 아직이에요** |
| 블랙리스트 화면 · 옛 판에서 가져오기 | 시험(블랙리스트 가져오기 · PowerShell 5.1 이 옛 판 코드로 적은 파일 · 옛 설정 파일 꼴 · 창과 매크로가 같이 쓰기 · 읽기만), 화면에 안 뜨는 창에서 단추를 차례로 눌러 보는 점검(`--click-black` · 매 빌드 — 지어낸 옛 폴더를 가져와서 던전 화면 칸까지 봄), 지어낸 이름으로 뽑은 창 그림으로 봤어요. 폴더 고르는 창은 손으로 눌러 보지 못했어요 |
| MuMu 플레이어 · 블루스택 | 부품만 있고 창에서는 고를 수 없어요 |
| 일일 숙제 | 아직 창에 없어요 |

처음 쓸 때는 바퀴 제한을 작게 두고 지켜보면서 써 주세요.

## 설정 · 기록이 저장되는 곳

| 파일 | 내용 |
|---|---|
| `%AppData%\SxsHelper\settings.json` | 설정 (고른 던전 · 스위치 · LD플레이어 폴더 · 업데이트 확인 여부) |
| `%AppData%\SxsHelper\macro.log` | 매크로가 한 일 (2 MB 를 넘으면 `macro.old.log` 로 넘겨요) |
| `%AppData%\SxsHelper\crash.log` | 창에서 뜻밖의 오류가 났을 때만 생겨요 |
| `%AppData%\SxsHelper\people\` | 블랙리스트(`blacklist.json` · `blacklist\` 이름 그림) · 최근 만난 사람(`seen.json` · `seen\`). PowerShell 판과 같은 꼴이에요 |

프로그램 폴더 밖에 따로 두어서 업데이트해도, 프로그램을 지워도 그대로 남아요.
「설정 → 폴더 열기」 로 바로 열 수 있어요.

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
| `src/Sxs.Core` | 창과 상관없는 속 부품 (설정 저장 · 업데이트 흐름 · 그림 비교 · 화면 표 · 에뮬레이터에 명령 넘기기 · 사람처럼 누르기 · 이름 찾기 · 블랙리스트 장부 · 던전 매크로 몸통). 시험은 여기를 봐요 |
| `src/Sxs.Windows` | 윈도우에만 있는 것: Windows 글자 읽기(한국어)로 이름 · 보상 수령 확인 창 읽기. 글자 읽기에 넣을 그림은 PowerShell 판과 점 하나까지 같게 만들어요 |
| `src/Sxs.App` | 창 (WPF) 과 Velopack 연결 |
| `src/Sxs.Cli` | 만드는 사람이 쓰는 명령줄 도구 (`sxs-cli`). 설치 파일에는 안 들어가요 |
| `data/` | 화면 자료: 어떤 그림이 어디에 보이면 어떤 화면인지 (`screens.toml` · `dungeons/<던전>/dungeon.toml`), 화면 지도 (`atlas/<구역>.toml`), 기준 그림 조각 (`ref/`) |
| `tests/Sxs.Tests` | 시험 |
| `tools/parity/` | PowerShell 판과 같은 값을 내는지 맞춰 볼 때 쓰는 스크립트 |
| `release-notes/` | 버전마다 바뀐 점. 업데이트 알림 창에 그대로 보여요 |
| `assets/` · `tools/` | 아이콘 · 아이콘을 그리는 스크립트 · 설치부터 업데이트까지 통째로 해 보는 시험 (`e2e-update.ps1`) |

### 창 없이 점검하기

```
SxsHelper.exe --version
SxsHelper.exe --info                         # 버전 · 설치 여부 · 설정 폴더
SxsHelper.exe --check-update                 # 새 버전이 있는지만 확인
SxsHelper.exe --render shot.png --state offer --scale 2   # 창을 그림으로 뽑기 (화면에는 안 떠요)
SxsHelper.exe --render shot.png --page dungeon --macro running
SxsHelper.exe --render shot.png --page black   # 블랙리스트 화면 (지어낸 이름으로)
SxsHelper.exe --look --seconds 5             # 던전 매크로를 누르지 않고 보기만 (창과 같은 길 · 에뮬레이터 화면은 찍어요)
SxsHelper.exe --drive --seconds 5            # 화면에 안 뜨는 창의 「시작하기」 → 「멈추기」 단추를 눌러 보기 (역시 보기만)
SxsHelper.exe --click-black                  # 화면에 안 뜨는 창의 블랙리스트 화면 단추 · 옛 판에서 가져오기를 차례로 눌러 보기 (지어낸 장부 · 진짜 설정 · 장부는 안 건드림)
```

결과는 `--out 파일` 을 붙이면 그 파일에 적혀요.

- `--page` 는 `dungeon` · `black` · `settings`. `black` 의 이름 · 이름 그림은 지어낸 것이에요 (진짜 장부는 안 읽어요). `--size 1080x575` 로 창 크기를, `--cycles 150` 으로 바퀴 제한 「직접」 줄을, `--notes 글.md` 로 알림 창의 바뀐 점을 바꿔 볼 수 있어요.
- `--state` (업데이트 쪽)에는 `start` · `uptodate` · `checkfailed` · `offer` · `downloading` · `waiting` · `applying` · `failed` · `updated` 를 쓸 수 있어요.
- `--macro` (던전 쪽)에는 `idle` · `running` · `break` · `stopping` · `stopped` · `off`(에뮬레이터 꺼짐) · `busy`(다른 매크로가 도는 중) · `nodata`(화면 자료 없음). 그림에 나오는 기록은 지어낸 것이에요.
- `--drive` 는 단추 → 매크로 → 창에 다시 그리기까지 진짜 창과 같은 길로 가요. 진짜 설정 파일은 건드리지 않아요. 블랙리스트는 진짜 자리에서 읽기만 해요 (보기만 하는 판은 최근 만난 사람도 안 남겨요).
- `--look` 은 `--dungeon` · `--difficulty` · `--ld-dir` · `--claim` 을 받아요. 누르기는 보내지 않고 기록에 「(누르지 않음)」 으로만 남겨요. 끝난 값: 돌았으면 0 · 다른 매크로가 도는 중이면 3 · 그 밖에는 1.
- 화면 자료(`data\`)는 프로그램 폴더 안에서 찾아요. `SXS_GAME_DATA` 로 다른 폴더를 줄 수 있어요. 자료를 못 읽어도 창은 켜지고 업데이트는 돼요 (던전 화면에 까닭이 보여요).

### 화면을 알아보는 법

찍은 화면(900 x 1600)의 정해진 자리를 기준 그림 조각과 견줘서, 색 차이의 평균이 6 이하면 「맞다」 로 봐요.
`data/screens.toml` 의 화면 줄을 위에서부터 보고, 적힌 그림이 다 맞는 첫 줄을 그 화면으로 골라요.
밀리는 목록의 카드는 제자리만 보지 않고 세로로 훑어 찾고, 찾은 만큼 누를 칸도 같이 옮겨요.

```
dotnet run --project src/Sxs.Cli -- table --data data --dungeon haesingung              # 고른 던전의 화면 표
dotnet run --project src/Sxs.Cli -- table --data data --dungeon haesingung --opt claim  # 「결과에서 보상 받기」 를 켰을 때
```

화면 줄에 `opt` 가 적혀 있으면 그 옵션을 켰을 때만 표에 들어가요. 꺼져 있으면 그 화면은 「모르는 화면」 이라 아무것도 누르지 않아요.

던전 흐름 밖의 화면(저택 · 메뉴 · 퀘스트 · 길드 · 팝업 …)은 **화면 지도** (`data/atlas/`) 가 이름을 붙이고, 화면 사이의 길을 적어 둬요.
지도는 화면 이름(제목 조각)만 보고, 팝업을 먼저, 그다음 조각이 많은 화면부터 봐요.

```
dotnet run --project src/Sxs.Cli -- atlas --data data                                    # 지도의 화면들
dotnet run --project src/Sxs.Cli -- atlas --data data --from guild_raid --to quest_weekly  # 두 화면 사이의 가장 짧은 길
```

### 에뮬레이터에 명령 넘기기

화면 찍기 · 누르기 · 키는 모두 안드로이드 셸 명령 한 줄이고, 에뮬레이터마다 넘기는 길만 달라요 (`src/Sxs.Core/Emulators`).

| 에뮬레이터 | 넘기는 길 | 켜져 있는지 · 주소 |
|---|---|---|
| LD플레이어 9 | `ld.exe -s <창 번호> "<명령>"` (ADB 디버깅을 안 켜도 돼요) | `ldconsole.exe list2` |
| MuMu 플레이어 12 | 함께 깔린 `adb.exe` | 명령줄 도구의 `info -v <창 번호>` · 없으면 `127.0.0.1:16384 + 32 x 창 번호` |
| 블루스택 5 | 함께 깔린 `HD-Adb.exe` (설정 → 고급에서 ADB 를 켜야 해요) | `bluestacks.conf` 와 켜져 있는 창 |

- 명령은 한 번에 하나만 나가요.
- 찍은 화면은 글자(base64)로 받아요. 받은 그림이 끝까지 오지 않았으면 바로 한 번 더 찍고, 그래도 안 되면 「못 찍음」 한 번으로 쳐요.
- 한 에뮬레이터 창은 한 프로그램만 쓰게 잠가요. PowerShell 판과 같은 잠금 이름을 써서, 둘을 같이 켜도 한쪽만 눌러요.

실제 에뮬레이터가 보이는지는 읽기만 하는 점검 명령으로 봐요. 찾기 · 켜짐 · 화면 설정 · 한 장 찍기 · 화면 이름까지 보고, **누르지 않아요.**
매크로(PowerShell 판 포함)가 도는 중이면 아무것도 보내지 않고 끝나요.

```
dotnet run --project src/Sxs.Cli -- probe --data data                       # LD플레이어 0번 창
dotnet run --project src/Sxs.Cli -- probe --emulator mumu --index 1 --data data
```

**아직 실제 에뮬레이터로는 확인하지 않았어요.** 지금 시험은 「가짜 컴퓨터」 (있는 파일 · 레지스트리 · 프로그램이 낼 답을 정해 둔 것) 로 명령이 맞게 나가는지, 답을 맞게 읽는지까지만 봐요.
진짜 컴퓨터에서 하는 일(프로그램 돌리기 · 레지스트리 · 켜진 프로세스 보기)은 윈도우 빌드에서 시험하고, 실제 에뮬레이터에서 찍고 누르는 것은 3단계에서 확인해요.

알고 있는 빈 곳:

- LD플레이어는 설치 폴더를 스스로 찾지 않고 `C:\LDPlayer\LDPlayer9` 로 봐요. 다른 곳에 깔았으면 창의 **설정 → 폴더 고르기** 로 알려 줘요.
- 해상도 · dpi 점검과 맞추기는 5단계예요. 지금은 설정값을 읽는 것까지만 있어요.

### PowerShell 판과 맞춰 보기

옮기는 동안에는 두 판이 같은 화면에서 같은 값을 내는지, 저장해 둔 화면으로 한 줄씩 맞춰 봐요.

```
powershell -File tools/parity/dump-golden.ps1 -Root <sxs-macro 폴더> -Out golden.txt
sxs-cli parity --golden golden.txt --shots <sxs-macro 폴더>\tests\shots --data data
```

수락 화면에서 같이 잡힌 사람의 이름 자리 · 이름 그림(글자 점 모양)을 찾는 부분도 같은 식으로 맞춰 봐요. 글자는 읽지 않아서 정답지에 닉네임이 들어가지 않아요.

```
powershell -File tools/parity/dump-names.ps1 -Root <sxs-macro 폴더> -Out names.txt
sxs-cli names --golden names.txt --shots <sxs-macro 폴더>\tests\shots
```

던전 매크로 몸통(화면을 보고 무엇을 누를지 정하는 부분)은 저장 화면을 차례로 보여 주며 돌려 봐요. 에뮬레이터는 쓰지 않고, 누르기는 기록에 「(시험)」 으로만 남아요. 시계가 가짜라(기다리면 시각만 가요) 바로 끝나고, 씨앗을 주면 늘 같은 기록이 나와요 — PowerShell 판을 같은 씨앗 · 같은 가짜 시계로 돌린 기록과 줄 단위로 같아야 해요.

```
sxs-cli run --replay <저장 화면 폴더> --data data --dungeon haesingung --seed 12345 --log new.log
```

`tools/parity/replay-parity.ps1` 이 이 비교를 통째로 해요: PowerShell 판의 **복사본**에 가짜 시계 · 씨앗 난수를 끼워 돌리고, 새 판과 기록을 견줘요.
옵션 묶음 아홉 가지(기본 · 블랙리스트 끔 · 보상 받기 · 따봉 끔 + 파트너 거절 · 다른 던전 · 다른 난이도 · 고른 곳에서 멈추기 · 아는 화면이 1분 안 나옴 · 정한 시간) × 찍는 시간 두 가지로 돌려요.
지금은 재생 여덟 묶음에서 152 가지가 전부 글자까지 같아요 (시각 · 누른 점 · 누르는 시간까지).
화면 파일은 PowerShell 판과 같은 이름 순으로 보여 줘요 (붙임표는 건너뛰고 · 기호 → 숫자 → 글자).

```
powershell -File tools/parity/dump-claim.ps1 -Root <sxs-macro 복사본> -Out claim.txt -Only <폴더 이름>
powershell -File tools/parity/replay-parity.ps1 -Old <sxs-macro 복사본> -Shots <저장 화면 폴더> -Cli sxs-cli.exe -Data data -Out <기록 둘 폴더> -Confirm claim.txt
```

- 「결과에서 보상 받기」 는 켰을 때만, 그리고 **확인 창을 읽을 수 있을 때만** 눌러요. 읽을 수 없으면(Windows 한국어 글자 읽기가 없음) 끈 것으로 돌고 그 까닭을 기록에 적어요.
  확인 창은 매크로가 스스로 「보상 수령」 을 누른 직후에만 찾고, 다 뜬 뒤에(두 번 봐서 「확인」 단추가 같은 자리일 때) 눌러요.
- 재생에서 확인 창을 보는 길은 둘이에요. `--confirm <정답지>` = PowerShell 판이 화면마다 낸 답(`dump-claim.ps1` — 단추 자리만 적고 읽은 글자는 안 적어요)대로 보기 (리눅스에서도 돼요).
  `--ocr windows` = 새 판이 Windows 글자 읽기로 직접 읽기 (윈도우에서만 · `replay-parity.ps1 -Ocr`). 둘 다 안 주면 늘 「확인 창이 아니다」 로 봐요.
- 블랙리스트 · 최근 만난 사람 파일(`blacklist.json` · `seen.json` · 이름 그림 폴더)은 PowerShell 판과 같은 꼴이에요. `sxs-cli people --dir <폴더>` 로 읽어 볼 수 있고
  (이름은 안 보여 주고 수 · 글자 수 · 이름 그림의 지문만), `sxs-cli run --replay … --people <폴더>` 는 그 블랙리스트로 수락 화면을 살펴요.
  `--ocr windows` 를 같이 주면 이름 글자도 읽어요 (안 주면 이름 그림으로만 맞춰요).
  이 파일들에는 같이 매칭된 다른 사람의 닉네임이 들어가요. 그 컴퓨터에만 두고 어디로도 보내지 않아요.
- `replay-parity.ps1` 은 **복사본에서만** 돌려요. 쓰던 폴더(블랙리스트 · 최근 만난 사람 · 기록이 있는 폴더)를 주면 멈춰요.

실제 에뮬레이터로 돌릴 때는 `sxs-cli live` 를 써요 (윈도우에서).

```
sxs-cli live --data data --dungeon haesingung                 # 보기만: 찍고 읽기만 하고, 누르려던 것은 기록에 「(누르지 않음)」 으로 남겨요 (60초 뒤 멈춤)
sxs-cli live --data data --dungeon haesingung --press yes     # 실제로 눌러요
```

- **기본은 누르지 않아요.** `--press yes` 를 줘야 실제로 눌러요. 멈추려면 Ctrl+C (하던 것까지만 하고 멈춤) 또는 `--stop-file` 로 준 파일을 만들어요.
- 시작하기 전에 읽기만 하는 점검을 해요: 에뮬레이터를 찾고 · 켜져 있는지 보고 · 한 장 찍어 900 x 1600 인지 봐요. 하나라도 아니면 까닭을 적고 시작하지 않아요.
- PowerShell 판 매크로와 같은 잠금을 잡아요. 그쪽이 돌고 있으면 시작하지 않고, 이쪽이 도는 동안에는 그쪽이 시작하지 않아요.
- 글자 읽기는 늘 켜요 (못 켜면 이름 그림으로만 맞추고, 「결과에서 보상 받기」 는 끈 것으로 돌아요). 블랙리스트는 `--people <폴더>` 를 줄 때만 봐요.
  보기만 할 때는 그 폴더의 「최근 만난 사람」 에 아무것도 남기지 않아요.
- 명령을 띄운 창 · 원격 연결이 닫혀도 `sxs-cli` 는 계속 돌 수 있어요. 실제로 누르게 할 때는 `--max-cycles` · `--seconds` · `--stop-file` 을 같이 주세요.
- 실제 화면에서 확인한 것 (LD플레이어 · 해신궁 유적 · 어려움): 저택에서 고른 던전 화면까지 길 찾기, 그리고 한 바퀴 (매칭 → 수락 → 준비 → 투표 → 결과 · 따봉 → 나가기 → 「정한 횟수를 채워서 멈춰요」).
  아직 실제로 밟아 보지 않은 것: 블랙리스트에 걸려 거절하기 · 「결과에서 보상 받기」 · 쉬는 시간 · 다른 에뮬레이터 (MuMu · 블루스택).

글자 읽기(Windows 글자 읽기 · 한국어)는 세 겹으로 맞춰 봐요. 모두 윈도우에서만 돌고, **읽은 글자는 어디에도 적지 않아요** (그림의 지문 · 글자 수와 글자의 지문 · 단추 자리만).

```
sxs-cli ocr-check                                                          # 이 컴퓨터에서 한국어 글자 읽기가 되는지

# 1) 글자 읽기에 넣는 그림이 같은가 (글자는 안 읽음)
powershell -File tools/parity/dump-ocr-pixels.ps1 -Root <sxs-macro 복사본> -Shots <저장 화면 폴더> -Out pixels-old.txt
sxs-cli ocr-pixels --shots <저장 화면 폴더> --out pixels-new.txt

# 2) 읽은 결과가 같은가: 수락 화면의 이름 · 화면마다 확인 창인지
sxs-cli ocr-names --shots <저장 화면 폴더> --data data --out names-new.txt
powershell -File tools/parity/dump-ocr-text.ps1 -Root <sxs-macro 복사본> -Shots <저장 화면 폴더> -Like names-new.txt -Out names-old.txt
powershell -File tools/parity/dump-claim.ps1 -Root <sxs-macro 복사본> -Shots <저장 화면 폴더> -Out claim-old.txt
sxs-cli ocr-claim --shots <저장 화면 폴더> --out claim-new.txt

# 3) 두 판이 각자 읽으면서 돌린 기록 · 장부가 같은가
powershell -File tools/parity/replay-parity.ps1 … -Ocr -Pick claim
powershell -File tools/parity/people-parity.ps1 -Old <sxs-macro 복사본> -Shots <저장 화면 폴더> -Cli sxs-cli.exe -Data data -Work <임시 폴더>
```

- 지금 가진 저장 화면에서: 넣는 그림 4,219장(이름 줄 3,185 · 확인 창 범위 1,034)의 지문이 전부 같고, 수락 화면 14장의 이름 37개를 다섯 가지로 읽은 것과 대표로 고른 글자(236줄)가 전부 같고,
  확인 창인지 본 답이 517장 모두 같아요 (확인 창은 그중 한 장뿐이에요 — 뜨는 도중의 화면). 「결과에서 보상 받기」 재생은 두 판이 각자 읽어도 기록이 같고,
  장부는 재생 네 묶음에서 「최근 만난 사람」(읽은 글자 · 때 · 이름 그림) 과 블랙리스트에 걸려 거절하는 기록(이름 그림으로 · 적어 넣은 이름으로)이 24 가지 모두 같아요.
- `people-parity.ps1` 은 다른 사람의 닉네임을 다뤄요. 화면에는 수와 같음 · 다름만 찍고, 끝나면 만든 장부 · 기록을 지워요. 복사본에서만 돌려요.
- 잘려서 못 읽는 화면 파일은 새 판이 건너뛰어요 (PowerShell 판은 읽는 데까지 읽어요).

- 저장 화면(찍은 화면 그대로)과 정답지는 이 저장소에 없어요. 화면에 다른 사람 닉네임이 보여서 올리지 않아요.
  저장소의 시험은 빈 바탕에 기준 그림 조각을 붙여 만든 화면으로 봐요.
- 일부러 다르게 한 것이 둘 있어요.
  - 끝이 잘린 화면 그림은 읽지 않아요 (PowerShell 판은 아래쪽이 빈 채로 읽었어요).
  - 로비 맵에서 맨 위 줄에 칸이 여럿이면 왼쪽 칸을 골라요 (PowerShell 판은 그중 어느 칸을 고를지 정해져 있지 않았어요).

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
- 화면 자료 읽기: [Tomlyn](https://github.com/xoofx/Tomlyn) (BSD-2-Clause · `src/Sxs.App/Licenses/Tomlyn-LICENSE.txt`)
- 그림 읽기: [StbImageSharp](https://github.com/StbSharp/StbImageSharp) (Public Domain 또는 MIT)
- 켜져 있는 블루스택 창 알아내기: [System.Management · System.CodeDom](https://github.com/dotnet/dotnet) (MIT · `src/Sxs.App/Licenses/dotnet-LICENSE.txt`)
- 글자 읽기에 넣을 그림 만들기: [System.Drawing.Common](https://github.com/dotnet/winforms) (MIT · `src/Sxs.App/Licenses/dotnet-LICENSE.txt`)
- Windows 글자 읽기 연결: .NET 의 윈도우용 묶음에 든 Windows SDK 연결 부품 (`Microsoft.Windows.SDK.NET.dll` · `WinRT.Runtime.dll` · Microsoft · [C#/WinRT](https://github.com/microsoft/CsWinRT) 는 MIT)

「소드 x 스태프」 와 그 이름 · 그림은 게임 회사의 것이에요.
이 저장소에 든 게임 그림은 화면을 알아보는 데 쓰는 단추 · 제목 조각(`data/` 아래 `ref/` 폴더들)뿐이고, 위의 MIT 라이선스는 그 그림에는 해당하지 않아요.
