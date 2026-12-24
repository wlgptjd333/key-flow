<p align="center">
  <img src="assets/logo.png" width="96" alt="KeyFlow logo">
</p>

<h1 align="center">KeyFlow</h1>

<p align="center">
  녹화하고, 글자로 고치고, 반복하는 Windows 키보드 · 마우스 자동화 도구<br>
  <sub>Record, edit as plain text, and repeat — a lightweight keyboard & mouse automation tool for Windows</sub>
</p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/badge/download-KeyFlow.exe-5484ff?style=flat-square" alt="Download"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-555?style=flat-square" alt="Windows">
  <img src="https://img.shields.io/badge/.NET%20Framework-4.x-512bd4?style=flat-square" alt=".NET Framework">
  <img src="https://img.shields.io/badge/license-MIT-2ea043?style=flat-square" alt="MIT">
</p>

<p align="center">
  <img src="assets/screenshot.png" width="760" alt="KeyFlow screenshot">
</p>

## 특징

- **설치 없는 실행 파일 하나** — 100KB 남짓한 `KeyFlow.exe` 하나로 동작합니다. Windows 에 기본으로 들어 있는 .NET Framework 만 사용합니다.
- **녹화 → 스크립트** — 키보드(선택하면 마우스 클릭까지)를 녹화하면 사람이 읽을 수 있는 스크립트로 바뀝니다. 글자만 고치면 키와 시간이 바뀝니다.
- **간단한 스크립트 언어** — `press`, `wait`, `click`, `loop`, `if` 정도만 알면 됩니다. 복사/붙여넣기로 공유할 수 있습니다.
- **화면 인식** — 화면 일부를 드래그해서 저장하면, 그 이미지가 나타날 때까지 기다리거나 클릭하거나 조건으로 쓸 수 있습니다. 특정 위치의 색으로도 분기할 수 있습니다.
- **IDE 같은 편집기** — VS Code · JetBrains 처럼 `Ctrl+/` 로 줄을 잠시 끄고 켜기(주석, `loop`/`if` 줄에서는 블록 통째로), `Ctrl+D` 줄 복제, `Alt+↑/↓` 줄 옮기기, `Ctrl+Shift+K` 줄 삭제, `Tab`/`Shift+Tab` 여러 줄 들여쓰기, `Ctrl+F`/`Ctrl+H` 찾기·바꾸기, `Ctrl+G` 줄 이동, `Ctrl+R` 고른 줄만 한 번 실행, `Ctrl+Tab` 다음 매크로, Enter 자동 들여쓰기 · `}` 자동 닫기, 문법 색, 매크로별 되돌리기. 편집기 단축키는 **설정 → 편집기 단축키** 에서 모두 바꿀 수 있습니다.
- **게임 위 알림** — 게임을 하는 동안 시작 · 정지 · 녹화 · 오류를 화면 위쪽에 잠깐 보여 줍니다. 클릭을 막지 않고, 설정에서 끌 수 있습니다.
- **단축키** — 시작/정지·녹화 단축키를 바꿀 수 있고, 매크로마다 전용 단축키를 따로 정할 수 있습니다.
- **매크로 관리** — 위쪽 '관리' 버튼에서 여러 매크로를 골라 한 번에 지우기(Delete → Enter, Ctrl+Z 로 되돌리기), 순서·이름 바꾸기.
- **반복** — 무한 반복 버튼 하나, 또는 횟수 지정. 스크립트 안에서 `loop` 로 부분 반복도 됩니다.
- **입력 보낼 곳 선택** — 기본은 지금 켜진 창 어디든(전체). 프로그램을 고르면 그 프로그램이 활성일 때만 입력하고, 다른 창으로 가면 자동으로 멈췄다가 돌아오면 이어서 실행합니다.
- **백그라운드 입력** — 일반 프로그램이라면 다른 작업을 하는 동안 그 창에만 입력을 보낼 수 있습니다. 게임은 구조적으로 불가능합니다 ([왜 안 되는지](docs/BACKGROUND.md)).

## 다운로드

[Releases](../../releases/latest) 에서 `KeyFlow.exe` 를 받아 실행하면 됩니다.

> 서명되지 않은 프로그램이라 처음 실행할 때 "Windows의 PC 보호" 창이 뜰 수 있습니다. **추가 정보 → 실행** 을 누르세요.
> 전역 키보드 훅을 사용하기 때문에 일부 백신이 오탐할 수 있습니다. 소스를 직접 [빌드](#직접-빌드)해서 써도 됩니다.

매크로와 설정은 실행 파일 옆의 `KeyFlow.json` 에, 캡처한 이미지는 `images` 폴더에 저장됩니다.
저장 도중 프로그램이 꺼져도 파일이 깨지지 않도록 임시 파일에 먼저 쓴 뒤 바꿔치기하고, 파일이 깨져 있으면 `KeyFlow.json.broken-날짜` 로 백업한 뒤 알려 줍니다.

## 빠르게 써 보기

1. **녹화** (`F8`) → 원하는 키를 누르고 → 다시 `F8`. 녹화 내용이 새 매크로 스크립트로 저장됩니다.
2. 스크립트에서 바꾸고 싶은 키나 시간을 **글자로 고칩니다**. (`press E` → `press Q`, `wait 100` → `wait 300`)
3. **시작** (`F6`). 다시 `F6` 을 누르면 멈춥니다. 기본은 무한 반복입니다.

## 스크립트

```text
# 확인 버튼이 뜨면 누르고, 아니면 단축키 반복
loop 0 {
    if image 확인버튼.png {
        click image 확인버튼.png
        wait 500
    } else {
        press E
        wait 100 200
        press Ctrl+S
    }
    wait 300
}
```

| 명령 | 설명 |
|---|---|
| `press E` | E 한 번 누르기 |
| `press E 300` | 0.3초 동안 누르고 있기 |
| `press Ctrl+C` | 키 조합 |
| `down W` / `up W` | 누른 채로 두기 / 떼기 |
| `type 안녕하세요` | 글자 입력 (유니코드) |
| `wait 100` | 0.1초 기다리기 |
| `wait 100 300` | 100~300ms 사이 랜덤 대기 |
| `click` / `click 800 450` | 지금 위치 / 지정 위치 클릭 |
| `click right` | 오른쪽 클릭 |
| `move 800 450` | 마우스 이동 |
| `mdown` / `mup` | 마우스 버튼 누른 채로 / 떼기 |
| `scroll down 3` / `scroll up 3` | 마우스 휠 (뒤에 `x y` 를 붙이면 그 위치에서) |
| `window 프로그램 x y 너비 높이` | 아래 좌표를 찍을 때의 창 자리. 창을 옮기거나 크기를 바꿔도 같은 자리를 클릭 (녹화하거나 위치를 찍으면 자동으로 들어감) |
| `loop 5 { … }` | 5번 반복 (`loop 0` = 무한) |
| `break` / `stop` | 반복 빠져나가기 / 매크로 끝내기 |
| `wait image 버튼.png [최대ms]` | 이미지가 보일 때까지 기다리기 |
| `click image 버튼.png` | 이미지가 보이면 그 가운데 클릭 |
| `if image 버튼.png { … } else { … }` | 이미지가 보일 때만 실행 |
| `if not image 버튼.png { … }` | 안 보일 때만 실행 |
| `if color 800 450 FF8800 { … }` | 그 위치 색이 맞을 때만 실행 |
| `wait color 800 450 FF8800` | 그 색이 될 때까지 기다리기 |
| `… in x1 y1 x2 y2` | 이미지 명령 뒤에 붙이면 그 영역에서만 찾음 (더 빠름) |
| `# 메모` | 주석 |

키 이름: `A`~`Z`, `0`~`9`, `F1`~`F24`, `Space`, `Enter`, `Tab`, `Esc`, `Shift`, `Ctrl`, `Alt`, `Up`/`Down`/`Left`/`Right`, `Num0`~`Num9` 등.
문법 오류가 있으면 해당 줄 번호가 빨갛게 표시되고, 상태 표시줄에 이유가 나옵니다.

## 입력 보낼 곳

메인 화면의 **입력 보낼 곳** 에서 고릅니다.

| 선택 | 동작 | 언제 쓰나 |
|---|---|---|
| **전체** (기본값) | 지금 활성화된 창이 어디든 실제 키보드처럼 입력 (`SendInput`, 스캔코드) | 여러 프로그램을 오가며 쓰는 매크로. KeyFlow 창 자체에는 입력하지 않습니다. |
| **프로그램 선택** (예: Roblox) | 고른 프로그램이 활성일 때만 입력하고, 다른 창으로 가면 자동으로 멈췄다가 돌아오면 이어서 실행 | 게임 매크로. 다른 창에 키가 새지 않고, 게임도 동작합니다. |
| **프로그램 선택 + 백그라운드** (설정) | 고른 창에 `WM_KEYDOWN` · `WM_CHAR` · 마우스 메시지를 직접 보냄 | 화면 포커스와 마우스를 전혀 건드리지 않습니다. 메모장 같은 일반 Win32 프로그램 전용입니다. |

> **마우스 녹화는 클릭 · 휠만 기록합니다.** 마우스를 움직여 카메라를 돌리는 동작(Roblox 의 오른쪽 드래그 등)은 녹화되지 않습니다. 화면 위 버튼을 누르는 클릭 매크로에 쓰세요. Roblox 에서 Shift Lock 이나 1인칭처럼 커서가 화면 가운데에 고정된 상태에서는 클릭 위치를 옮길 수 없습니다.

> **게임은 백그라운드 입력이 되지 않습니다.** 대부분의 게임은 창이 활성화돼 있을 때만 Raw Input / DirectInput 으로 키를 읽기 때문에, 비활성 창에 보낸 메시지는 무시됩니다. 게임 클라이언트를 건드리지 않고 이를 우회하는 방법은 없어서 KeyFlow 는 지원하지 않습니다. 게임에서는 **프로그램 선택** 을 사용하세요. 자세한 이유와 다른 도구들의 방식, 대안은 [docs/BACKGROUND.md](docs/BACKGROUND.md) 에 정리했습니다.

이미지 / 색 인식은 백그라운드 모드에서 `PrintWindow` 로 대상 창을 직접 캡처하므로, 창이 다른 창에 가려져 있어도 동작합니다.

## 직접 빌드

Visual Studio 나 .NET SDK 없이, Windows 에 기본 포함된 C# 컴파일러로 빌드합니다.

```powershell
.\build.ps1              # dist\KeyFlow.exe 생성
.\build.ps1 -Test        # 빌드 + 전체 테스트 (실제 백그라운드 입력 테스트 포함)
.\build.ps1 -Test -CI    # 화면/입력이 필요 없는 테스트만
```

GitHub Actions 가 push 마다 빌드와 테스트를 돌리고, `v*` 태그를 올리면 릴리스에 `KeyFlow.exe` 를 자동으로 첨부합니다.

## 구조

```text
src/
├─ Core/                     UI 와 분리된 엔진 (테스트 대상)
│  ├─ Script.cs              스크립트 파서: 줄 단위 토큰화 → 명령 트리 (loop / if / else 블록 스택)
│  ├─ Editing.cs             편집기 동작: 주석 토글 · 줄 편집 · 자동 들여쓰기 · 찾기 · 되돌리기 기록 · 문법 색 · 편집기 단축키
│  ├─ Output.cs              입력 출력부: FgOut(SendInput) · BgOut(PostMessage)
│  ├─ WinFrame.cs            창 기준 좌표 (window 줄)
│  ├─ Vision.cs              화면/창 캡처와 템플릿 이미지 매칭
│  ├─ Keys.cs                키 이름 ↔ 가상 키 코드, 단축키 조합
│  ├─ Native.cs              Win32 P/Invoke
│  ├─ Models.cs              저장 데이터 (JSON)
│  └─ StoreFile.cs           저장 파일 읽기/쓰기 (임시 파일 → 바꿔치기, 깨진 파일 감지)
├─ UI/
│  ├─ MainForm*.cs           partial class 로 역할별 분리
│  │                         (Storage · Settings · Targets · Editor · Code(IDE 단축키·찾기·색) · Input(훅·녹화) · Runner(실행))
│  ├─ Toast.cs               게임 위에 잠깐 뜨는 알림
│  ├─ Gutter.cs              줄 번호 · 실행 중인 줄 · 오류 줄 표시
│  └─ SnipForm.cs            화면 영역 선택(캡처) 오버레이
└─ Program.cs
tests/Tests.cs               파서 · 이미지 매칭 · 백그라운드 입력 테스트
tests/EditorTests.cs         편집기 동작 테스트 (주석 · 줄 편집 · 찾기 · 되돌리기 · 색 · 단축키)
```

**실행 흐름**: 스크립트 텍스트 → `ScriptParser.Parse` → `List<Cmd>` 트리 → 백그라운드 스레드에서 `Exec` 가 재귀적으로 실행 → `IOut` 구현체가 실제 입력을 보냄.
정지 요청은 `ManualResetEvent` 로 모든 대기 지점에서 즉시 반영되고, 멈출 때 눌려 있던 키/버튼은 자동으로 뗍니다.

### 구현 포인트

- **전역 단축키 · 녹화** — `WH_KEYBOARD_LL` / `WH_MOUSE_LL` 저수준 훅. `LLKHF_INJECTED` 플래그로 매크로가 보낸 입력과 사람이 누른 입력을 구분해, 실행 중에도 단축키가 꼬이지 않습니다.
- **게임 호환 입력** — 가상 키 대신 스캔코드(`KEYEVENTF_SCANCODE`)로 보냅니다. 마우스는 커서를 옮긴 뒤 실제 이동 이벤트(`MOUSEEVENTF_MOVE | ABSOLUTE`)와 1px 흔들기를 보내고, 게임이 프레임 사이에 놓치지 않도록 이동과 클릭 사이에 한 프레임 이상 기다립니다.
- **정확한 타이밍** — 실행 중에는 `timeBeginPeriod(1)` 로 타이머 해상도를 1ms 로 올립니다.
- **이미지 매칭** — 템플릿에서 고르게 뽑은 샘플 픽셀로 후보를 먼저 거르고, 통과한 위치만 전체 비교합니다. 채널별 허용 오차 + 픽셀 4% 불일치 허용. 2560×1600 전체 화면 검색 약 15~30ms, 마지막으로 찾은 위치를 먼저 확인해서 화면이 그대로면 거의 즉시 끝납니다. `in x1 y1 x2 y2` 로 검색 영역을 좁힐 수 있습니다.
- **프로그램별 입력 제한** — 입력 직전마다 활성 창의 프로세스 이름을 확인해서, 고른 프로그램이 아니면 눌려 있던 키를 떼고 기다렸다가 돌아오면 다시 누릅니다. 스토어 앱처럼 여러 앱이 한 호스트 프로세스를 쓰는 경우는 창 제목으로 구분합니다. KeyFlow 자기 창에는 어떤 모드에서도 입력하지 않습니다.
- **DPI 대응** — Per-Monitor v2 DPI 인식으로 실행해, 배율이 다른 모니터가 섞여 있어도 좌표가 물리 픽셀로 일치합니다. 주 모니터 왼쪽/위 모니터의 음수 좌표도 지원합니다.

## 주의

자동화를 사용할 때는 대상 프로그램이나 서비스의 이용 규칙을 지켜 주세요.

## 라이선스

[MIT](LICENSE)
