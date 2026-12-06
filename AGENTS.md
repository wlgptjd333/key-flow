# AGENTS.md — KeyFlow

모든 AI 코딩 에이전트(Claude Code, Gemini/Antigravity, Codex 등)가 이 레포에서 작업할 때 먼저 읽는 파일입니다. 기능 · 스크립트 문법 · 구조는 [README.md](README.md)에 있습니다. 결정 기록은 [docs/decisions.md](docs/decisions.md).

## 한눈에

- Windows용 키보드 · 마우스 매크로 도구. WinForms, **.NET Framework 4.x**, 실행 파일 하나(`KeyFlow.exe`). MIT, 공개 레포.
- 사용자는 주로 Roblox 키 · 클릭 매크로로 씁니다. 사용자가 "매크로"라고 하면 이 앱입니다.
- 버전: `src/Properties/AssemblyInfo.cs` (2026-12-06 기준 main 1.3.0). 릴리즈 노트는 `.github/release-notes.md`.

## 사용자와 일하는 방식 (모든 에이전트 공통)

이 레포는 **Claude Code와 Gemini(Antigravity) 등 여러 AI 에이전트가 같이 씁니다.** 규칙은 이 파일 하나에만 적고, `CLAUDE.md`는 이 파일을 불러오기만 합니다. 규칙을 바꾸면 이 파일을 고치세요.

- **사용자는 개발자가 아닙니다.** 한국어로, 결과부터, 짧게 보고합니다. 무엇을 확인했고 무엇을 못 했는지 구분해서 말합니다. 확인하지 않은 것을 "됐다"고 하지 않습니다.
- **같은 걸 반복해서 묻지 마세요.** 사용자는 "알아서 해 줘"를 원합니다. 되돌릴 수 있는 일(브랜치, PR, 머지, 릴리즈, 설치)은 끝까지 하고 결과만 알립니다. 되돌릴 수 없는 일(데이터 삭제, 서명 키 변경, 외부로 보내는 메시지, 결제)만 먼저 묻습니다.
- **디자인 · 사용성이 최우선입니다.** 글은 적게, 화면은 덜 복잡하게. 꼭 필요한 것만 보이고 고급 설정은 한 단계 안쪽에. 같은 일을 하는 버튼을 두 개 만들지 않습니다. 눌릴 것처럼 보이면 눌렸을 때 당연한 일을 해야 합니다. 아무 일도 안 하는 줄을 남기지 않습니다.
- **UI를 내보내기 전에** 처음 쓰는 사람처럼 모든 화면을 다시 보고 중복 · 헷갈리는 이름을 찾습니다. 선택지를 사용자에게 고르라고 하기보다 스스로 비판하며 다듬어서 결정합니다.
- **비밀값은 절대 출력 · 커밋하지 않습니다**(API 키, 키스토어, 비밀번호, 토큰). 사용자의 로그인 · 약관 동의는 사용자가 직접 합니다.
- **사용자가 폰 · PC를 쓰는 중이면 조작하지 않습니다.** 먼저 지금 화면을 확인합니다. 폰의 앱은 지우지 않고 `adb install -r`로 덮어 설치합니다.

### 여러 에이전트가 같이 쓸 때

- `main`에 직접 push하지 않습니다. 에이전트마다 자기 접두어 브랜치를 씁니다: Claude `claude/…`, Gemini `gemini/…`. 다른 에이전트의 브랜치를 rebase · force-push하지 않습니다.
- 작업 시작 전에 `git fetch`로 `main`을 최신으로 받습니다. 버전 번호를 올리는 레포라면 머지 직전에 `main`의 번호를 다시 확인해 겹치지 않게 합니다.
- 한 PR에는 한 가지 변경. PR 설명에 무엇을 확인했는지 적습니다.
- 사용자에게서 새로 알게 된 규칙이나 결정은 대화에만 두지 말고 이 파일(규칙) 또는 `docs/decisions.md`(결정 기록)에 적어 다음 에이전트가 읽게 합니다.

## 빌드 · 테스트 · 배포

- 빌드는 Windows에 기본 포함된 `csc.exe`만 씁니다(Visual Studio · .NET SDK 불필요): `.\build.ps1` → `dist\KeyFlow.exe`, `.\build.ps1 -Test` (실제 입력 테스트 포함), `.\build.ps1 -Test -CI` (화면 없는 테스트만). 클라우드 컨테이너에는 .NET이 없어 빌드가 안 됩니다. 사용자 PC에서 합니다.
- CI(`.github/workflows/build.yml`): push · PR마다 빌드 + 테스트, `v*` 태그를 올리면 릴리즈에 `KeyFlow.exe` 첨부.
- 코드 구조: `src/Core`(UI와 분리된 엔진, 테스트 대상), `src/UI`(MainForm을 역할별 partial class로 나눔). 새 로직은 가능한 한 Core에 두고 `tests/Tests.cs`에 테스트를 추가합니다.
- C# 버전은 .NET Framework 4 기본 `csc`가 받는 문법(C# 5)까지입니다. 최신 문법(`$"..."`, `?.`, `=>` 멤버 등)을 쓰면 빌드가 깨집니다. 주변 코드에 맞추세요.

## 사용자 PC에 설치된 앱

- 설치 위치: `C:\Users\User\Desktop\KeyFlow\` (`KeyFlow.exe` + 사용자의 매크로 `KeyFlow.json` + `images\`). **`KeyFlow.json`과 `images\`는 사용자의 데이터입니다. 지우거나 덮어쓰지 마세요.**
- PC의 소스 클론: `C:\Users\User\dev\key-flow`.
- exe 교체 순서: 앱이 쉬는 중(상태 "준비됨")인지 확인 → 앱을 정상 종료(종료할 때 저장됨) → 기존 exe와 json을 `.bak`으로 백업 → 새 exe로 교체 → 다시 실행.

## 주의 (2026-12-06 기준)

- **PC에서 쓰는 exe에는 아직 GitHub에 올라가지 않은 기능이 있습니다.** 여러 매크로 한꺼번에 삭제(삭제 버튼 → 여러 개 선택, Del은 확인 없이 삭제, Ctrl+Z 되돌리기 20단계)는 PC 클론의 로컬 브랜치 `claude/multi-delete-macros`(커밋 50a3420)에만 있습니다. **main에서 다시 빌드해 설치하면 이 기능이 사라집니다.** 새 작업 전에 이 브랜치를 push하고 PR로 main에 합치세요(push는 사용자 확인 후).
- 원격 브랜치 `claude/roblox-mouse-1796525526`(관리 창, 70ms hover)는 설치된 적 없는 실험입니다.
- 게임은 백그라운드 입력이 구조적으로 안 됩니다([docs/BACKGROUND.md](docs/BACKGROUND.md)). 게임 클라이언트를 건드리는 우회는 하지 않습니다.
