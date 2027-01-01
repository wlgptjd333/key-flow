# 게임은 왜 백그라운드 입력이 안 될까

> 요약: **게임은 창이 활성화돼 있을 때만 키를 읽는다.** 게임 클라이언트를 건드리지 않는 방법으로는 "다른 창을 쓰는 동안 게임에만 키 보내기" 가 불가능하다. KeyFlow 는 대신 **다른 창으로 가면 자동으로 멈추는** 방식으로 키가 엉뚱한 곳에 들어가지 않게 한다.

## Windows 에서 키 입력이 전달되는 길

```text
키보드 ─▶ 드라이버 ─▶ Raw Input Thread ─┬─▶ (활성 창의 스레드) WM_KEYDOWN / WM_CHAR
                                        ├─▶ (활성 창, 등록된 경우) WM_INPUT  ← Raw Input
                                        └─▶ 키 상태 테이블                   ← GetAsyncKeyState / DirectInput
```

| 보내는 방법 | 어디로 가나 | 게임에서 |
|---|---|---|
| `SendInput` (KeyFlow **일반** 모드) | 실제 키보드처럼 위 경로 맨 앞에 들어감 → **활성 창** | 동작함 |
| `PostMessage(WM_KEYDOWN)` (KeyFlow **백그라운드** 모드, AutoHotkey `ControlSend`) | 지정한 창의 메시지 큐에 직접 넣음 | 대부분 **무시** |

메모장 같은 일반 프로그램은 `WM_KEYDOWN` / `WM_CHAR` 메시지로 키를 처리하기 때문에 메시지를 직접 넣어도 반응한다.
게임은 보통 **Raw Input(WM_INPUT)** 이나 **DirectInput**, 또는 매 프레임 **키 상태를 직접 조회** 해서 입력을 읽는다. 이 경로는 실제 입력 장치에서 활성 창으로만 흘러가므로, 메시지를 흉내 내도 게임은 키가 눌렸다고 보지 않는다. 또 많은 게임은 일부러 **창이 비활성화되면 입력을 무시** 한다 (Alt+Tab 중에 캐릭터가 움직이지 않도록).

### 실제로 확인한 것

- Roblox 에서 `PostMessage` 로 보낸 키는 창이 비활성일 때 무시됐다 (2026-11, 직접 확인).
- 가장 널리 쓰이는 오픈소스 Roblox 매크로인 Natro Macro 도 Roblox 창이 활성화돼 있어야 입력이 들어가고, 최소화하거나 가리면 안 된다고 안내한다. ([Natro 빠른 시작](https://www.mintlify.com/NatroTeam/NatroMacroDev/quickstart))

## 다른 도구들은 어떻게 하나

| 방식 | 예 | 결과 |
|---|---|---|
| 활성 창에 입력 | TinyTask, Pulover's Macro Creator, Natro Macro, KeyFlow 일반 모드 | 확실히 동작. 대신 그동안 다른 작업 불가 |
| 창에 메시지 직접 보내기 | AutoHotkey `ControlSend`, KeyFlow 백그라운드 모드 | 일반 프로그램만 동작, 게임은 대부분 무시 ([AutoHotkey 포럼](https://autohotkey.com/boards/viewtopic.php?p=60519)) |
| 입력할 때만 창 전환 | 일부 Anti-AFK 도구 | 화면이 계속 깜빡이고, 전환이 막히면(시작 메뉴 등) **다른 창에 키가 들어감**. KeyFlow 에서 시험했다가 이 문제로 제거함 |
| 드라이버 수준 입력 | Interception 드라이버 | 하드웨어처럼 보이지만 결국 **활성 창** 으로 감 — 백그라운드 문제는 그대로 |
| 게임 프로세스 안에 주입 | DLL 인젝션, 메모리 조작 | 게임 클라이언트 변조. 안티치트 위반이자 계정 정지 사유 — **KeyFlow 는 지원하지 않음** |

## 그럼 어떻게 써야 하나

1. **일반 모드 + 자동 일시정지 (KeyFlow 1.1 기본값)**
   매크로를 시작한 창이 활성일 때만 입력한다. 다른 창으로 가면 눌려 있던 키를 떼고 멈췄다가, 돌아오면 다시 이어서 한다. 다른 창에 키가 새지 않는다.
2. **모니터가 두 개라면**
   게임을 한쪽에 띄워 두고, 다른 모니터에서 영상 보기처럼 **키보드를 쓰지 않는** 일을 한다. 클릭하는 순간 그 창이 활성화되므로 매크로는 일시정지된다.
3. **남는 PC / 노트북**
   다른 기기에서 게임과 KeyFlow 를 돌리면 지금 PC 는 자유롭게 쓸 수 있다. 가장 확실한 "진짜 백그라운드"다.
4. **가상 머신 / 샌드박스**
   게임에 따라 다르다. Roblox 는 안티치트(Hyperion)가 가상 머신을 막는다고 알려져 있다. ([Roblox DevForum](https://devforum.roblox.com/t/the-new-roblox-64-bit-byfron-client-forbids-wine-users-from-using-it-most-likely-unintentional/2305528/80))
5. **원격 데스크톱**
   일반 Windows 는 동시에 한 사람만 로그인한 화면을 쓸 수 있어서, 같은 PC 안에서 따로 돌리는 용도로는 쓸 수 없다. 다른 PC 에 원격으로 접속해 돌리는 경우에도 연결을 끊으면 화면이 사라져 매크로가 멈춘다는 보고가 많다. ([AutoIt 포럼](https://www.autoitscript.com/forum/topic/204318-autoit-stops-working-after-disconnecting-from-rdp))

> 매크로를 쓸 때는 게임이나 서비스의 이용 규칙을 확인한다.
