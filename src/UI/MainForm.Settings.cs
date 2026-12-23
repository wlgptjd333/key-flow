using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace KeyFlow
{
    partial class MainForm
    {
        // ─────────────────────── 설정 / 도움말 ───────────────────────
        void ApplyHotkeys()
        {
            hkPlay = Hotkey.Parse(store.HotPlay);
            hkRec = Hotkey.Parse(store.HotRec);
            hkPos = Hotkey.Parse(store.HotPos);
            ApplyEditorKeys();
            var list = new List<KeyValuePair<Macro, Hotkey>>();
            foreach (var m in store.Macros)
            {
                var h = string.IsNullOrEmpty(m.Hotkey) ? null : Hotkey.Parse(m.Hotkey);
                if (h != null) list.Add(new KeyValuePair<Macro, Hotkey>(m, h));
            }
            macroHotkeys = list;
        }

        void ShowSettings()
        {
            var f = DarkDialog("설정", 520, 448);
            f.Controls.Add(Lbl("단축키 — 칸을 누른 다음 원하는 키를 누르세요 (Ctrl/Shift/Alt 조합 가능)", Muted, fSmall, 18, 14));
            Func<string> getPlay = () => store.HotPlay; Func<string> getRec = () => store.HotRec; Func<string> getPos = () => store.HotPos;
            AddHotkeyRow(f, "시작 / 정지", 40, getPlay, v => store.HotPlay = v);
            AddHotkeyRow(f, "녹화 시작 / 끝", 82, getRec, v => store.HotRec = v);
            AddHotkeyRow(f, "위치 · 색 찍기", 124, getPos, v => store.HotPos = v);

            f.Controls.Add(Lbl("press 기본 누름 시간", TextC, fUi, 18, 180));
            TextBox tbHold; var pHold = TextBoxPanel(store.DefaultHold.ToString(), 70, true, out tbHold);
            pHold.Location = new Point(S(210), S(175));
            tbHold.TextChanged += (s, e) => { int v; if (int.TryParse(tbHold.Text, out v) && v > 0) { store.DefaultHold = v; MarkDirty(); parseDirty = true; } };
            f.Controls.Add(pHold);
            f.Controls.Add(Lbl("ms · 키가 씹히면 늘리기", Muted, fSmall, 286, 181));

            f.Controls.Add(Lbl("이미지 인식 허용 오차", TextC, fUi, 18, 222));
            TextBox tbTol; var pTol = TextBoxPanel(store.ImageTol.ToString(), 70, true, out tbTol);
            pTol.Location = new Point(S(210), S(217));
            tbTol.TextChanged += (s, e) => { int v; if (int.TryParse(tbTol.Text, out v) && v >= 0 && v <= 255) { store.ImageTol = v; MarkDirty(); } };
            f.Controls.Add(pTol);
            f.Controls.Add(Lbl("0~255 · 못 찾으면 늘리기", Muted, fSmall, 286, 223));

            var chk = new CheckBox(); chk.Text = "이 창을 항상 위에 표시"; chk.Checked = store.TopMost; chk.ForeColor = TextC;
            chk.Font = fUi; chk.AutoSize = true; chk.Location = new Point(S(18), S(266)); chk.FlatStyle = FlatStyle.Flat;
            chk.CheckedChanged += (s, e) => { store.TopMost = chk.Checked; TopMost = chk.Checked; f.TopMost = chk.Checked; MarkDirty(); };
            f.Controls.Add(chk);
            var chkToast = new CheckBox(); chkToast.Text = "게임 위에 시작 · 정지 알림 표시"; chkToast.Checked = store.ShowToast; chkToast.ForeColor = TextC;
            chkToast.Font = fUi; chkToast.AutoSize = true; chkToast.Location = new Point(S(210), S(266)); chkToast.FlatStyle = FlatStyle.Flat;
            chkToast.CheckedChanged += (s, e) => { store.ShowToast = chkToast.Checked; MarkDirty(); };
            tip.SetToolTip(chkToast, "다른 창을 쓰는 동안 시작 · 정지 · 녹화 · 오류를 화면 위쪽에 잠깐 보여 줘요. 클릭을 막지 않아요.");
            f.Controls.Add(chkToast);

            f.Controls.Add(Lbl("프로그램을 골랐을 때", TextC, fUi, 18, 304));
            var cbMode = DarkCombo(280); cbMode.Location = new Point(S(210), S(299));
            cbMode.Items.AddRange(new object[] { "그 창이 활성일 때만 입력 (게임 포함)", "백그라운드로 보내기 (일반 프로그램 전용)" });
            cbMode.SelectedIndex = store.TargetBackground ? 1 : 0;
            cbMode.SelectedIndexChanged += (s, e) => { store.TargetBackground = cbMode.SelectedIndex == 1; MarkDirty(); };
            tip.SetToolTip(cbMode, "그 창이 활성일 때만: 실제 키보드처럼 입력하고, 다른 창으로 가면 자동 일시정지. 게임도 동작해요.\n백그라운드: 포커스를 안 건드리고 창에 직접 보내요. 메모장 같은 일반 프로그램만 반응하고, 게임은 무시해요.");
            f.Controls.Add(cbMode);

            f.Controls.Add(Lbl("편집기 단축키", TextC, fUi, 18, 346));
            var bEdKeys = Btn("보기 · 바꾸기…", Chip, TextC, 230, 32, fUi); bEdKeys.Location = new Point(S(210), S(340));
            tip.SetToolTip(bEdKeys, "Ctrl+/ 줄 잠시 끄기, Ctrl+D 줄 복제, Ctrl+Tab 다음 매크로 같은 편집기 단축키를 보고 바꿔요");
            bEdKeys.Click += (s, e) => ShowEditorKeys(f);
            f.Controls.Add(bEdKeys);

            var close = Btn("닫기", Accent, Color.White, 100, 34, fUi); close.Location = new Point(S(402), S(396));
            close.DialogResult = DialogResult.OK;
            f.Controls.Add(close); f.AcceptButton = close;
            f.FormClosed += (s, e) => CancelCapture();
            f.ShowDialog(this);
            f.Dispose();
            UpdateButtons();
        }

        void AddHotkeyRow(Form f, string label, int y, Func<string> get, Action<string> set)
        {
            f.Controls.Add(Lbl(label, TextC, fUi, 18, y + 7));
            var b = Btn(get(), InputC, TextC, 230, 32, fBold); b.Location = new Point(S(210), S(y));
            b.Click += (s, e) =>
            {
                CancelCapture();
                b.Text = "키를 누르세요…"; SetBtnColor(b, Accent);
                BeginCapture(true, "새 단축키를 누르세요 · Esc = 취소", (vk, c, sh, a) =>
                {
                    SetBtnColor(b, InputC);
                    if (vk < 0) { b.Text = get(); return; }
                    string hk = Hotkey.Format(vk, c, sh, a);
                    string owner = string.Equals(hk, get(), StringComparison.OrdinalIgnoreCase) ? null : HotkeyOwner(hk, null);
                    if (owner != null)
                    {
                        MessageBox.Show(f, hk + " 는 이미 '" + owner + "' 에 쓰고 있어요.", "단축키", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        b.Text = get(); return;
                    }
                    set(hk); b.Text = hk; ApplyHotkeys(); UpdateButtons(); MarkDirty();
                });
            };
            f.Controls.Add(b);
        }

        void ShowHelp()
        {
            var f = DarkDialog("명령어 · 예제", 640, 640);
            f.FormBorderStyle = FormBorderStyle.Sizable; f.MinimizeBox = false;
            var box = new RichTextBox();
            box.Dock = DockStyle.Fill; box.ReadOnly = true; box.BorderStyle = BorderStyle.None; box.BackColor = EdBg; box.ForeColor = TextC;
            box.Font = fCodeSmall; box.DetectUrls = false; box.LanguageOption = RichTextBoxLanguageOptions.UIFonts;
            box.Text = HelpText + EditorHelp();
            var wrap = new Panel(); wrap.Dock = DockStyle.Fill; wrap.Padding = new Padding(S(16)); wrap.BackColor = EdBg;
            wrap.Controls.Add(box);
            f.Controls.Add(wrap);
            f.Show(this);
        }

        const string HelpText =
@"■ 키보드
press E            E 를 한 번 누르기
press E 300        0.3초 동안 꾹 누르기
press Ctrl+C       키 조합
down W             누른 채로 두기 (걷기 등)
up W               떼기
type 안녕하세요     글자 입력 (채팅)

■ 기다리기
wait 100           0.1초 기다리기 (1000 = 1초)
wait 100 300       100~300ms 사이 랜덤

■ 마우스
click              지금 마우스 위치 클릭
click 800 450      그 위치 클릭  (위치는 '클릭 위치' 버튼 + F9 로 찍기)
click right        오른쪽 클릭
click 800 450 500  0.5초 꾹 누르는 클릭
move 800 450       마우스만 이동
mdown / mup        마우스 버튼 누른 채로 / 떼기
scroll down 3      휠 아래로 3칸 (scroll up 3 = 위로)
scroll down 3 800 450   그 위치에서 휠

window 프로그램 x y 너비 높이
                   아래 좌표를 찍을 때의 창 자리. 녹화하거나 위치를 찍으면 자동으로 들어가요.
                   창을 옮기거나 크기를 바꿔도 그 창의 같은 자리를 클릭해요.
                   (이 줄을 지우면 늘 화면의 같은 자리를 클릭)

■ 반복
loop 5 {           안쪽을 5번 반복 (loop 0 = 무한)
    press E
}
break              반복 빠져나가기
stop               매크로 끝내기
(전체 반복은 위쪽 '반복' 에서: ∞ 무한 또는 횟수)

■ 화면 인식  ('이미지 캡처' 로 찾을 부분을 저장)
wait image 버튼.png          그 이미지가 보일 때까지 기다리기
wait image 버튼.png 5000     최대 5초만 기다리기
click image 버튼.png         보이면 그 가운데를 클릭 (없으면 넘어감)
if image 버튼.png {          보일 때만 실행
    press E
} else {                     안 보일 때 실행 (생략 가능)
    press Q
}
if not image 버튼.png {      안 보일 때만 실행
}
if color 800 450 FF8800 {    그 위치 색이 맞을 때만 실행 ('색 찍기' + F9)
}
wait color 800 450 FF8800    그 색이 될 때까지 기다리기

이미지 명령 뒤에 in x1 y1 x2 y2 를 붙이면 그 영역에서만 찾아서 더 빨라요
wait image 버튼.png in 0 0 800 600

■ 기타
# 메모                       # 뒤는 실행 안 됨 (줄 잠시 끄기: 아래 '편집기 단축키')

■ 키 이름
A~Z  0~9  F1~F12  Space  Enter  Tab  Esc  Backspace
Shift  Ctrl  Alt  Up  Down  Left  Right  Num0~Num9
-  =  [  ]  ;  '  ,  .  /  `

■ 예제 1 — 확인 버튼이 뜰 때마다 누르기
loop 0 {
    wait image 확인버튼.png
    click image 확인버튼.png
    wait 1000
}

■ 예제 2 — 상태 표시가 빨간색일 때만 다른 동작
if color 1200 80 D23C3C {
    press E
} else {
    press F
}
wait 300

■ 입력 보낼 곳
전체          지금 켜진 창이 어디든 입력해요. (기본값)
              KeyFlow 창 자체에는 입력하지 않아요.
프로그램 선택  고른 프로그램(예: Roblox)이 활성일 때만 입력해요.
              다른 창으로 가면 자동으로 멈추고, 돌아오면 이어서 해요.
              게임도 동작하고, 다른 창에 키가 새지 않아요.
              아직 안 켜져 있으면 켜지고 활성화될 때까지 기다려요.
백그라운드    설정 → '프로그램을 골랐을 때' 를 백그라운드로 바꾸면,
              포커스를 안 건드리고 그 창에만 보내요.
              메모장 같은 일반 프로그램 전용이고, 게임은 반응하지 않아요.";

    }
}
