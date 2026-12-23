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
    partial class MainForm : Form
    {
        // ── 색 ──
        static readonly Color Bg = Color.FromArgb(17, 19, 23);
        static readonly Color Panel1 = Color.FromArgb(24, 27, 33);
        static readonly Color EdBg = Color.FromArgb(22, 25, 31);
        static readonly Color InputC = Color.FromArgb(38, 43, 52);
        static readonly Color Chip = Color.FromArgb(44, 49, 59);
        static readonly Color TextC = Color.FromArgb(232, 235, 240);
        static readonly Color Muted = Color.FromArgb(140, 148, 162);
        static readonly Color Accent = Color.FromArgb(84, 132, 255);
        static readonly Color GreenC = Color.FromArgb(30, 160, 96);
        static readonly Color RedC = Color.FromArgb(220, 64, 74);
        static readonly Color RedText = Color.FromArgb(255, 120, 125);
        static readonly Color OkText = Color.FromArgb(110, 220, 150);
        static readonly Color WarnText = Color.FromArgb(255, 190, 90);
        static readonly Color KeyChip = Color.FromArgb(48, 78, 140);
        static readonly Color MouseChip = Color.FromArgb(98, 64, 150);
        static readonly Color WaitChip = Color.FromArgb(62, 68, 80);
        static readonly Color VisionChip = Color.FromArgb(22, 120, 120);

        const int R_OK = 0, R_STOP = 1, R_BREAK = 2, R_END = 3;

        float scale = 1f;
        int S(int v) { return (int)Math.Round(v * scale); }
        Font fUi, fBold, fSmall, fTitle, fBig, fCode, fCodeSmall;

        Store store; string storePath;
        string ImgDir { get { return Path.Combine(Path.GetDirectoryName(storePath), "images"); } }

        ComboBox cbMacros, cbTarget;
        Button btnPlay, btnRec, btnRecKeys, btnRecMouse, btnInf, btnPos, btnColor, btnMacroHot;
        Panel countBox; TextBox tbCount, tbFrom, tbTo;
        RichTextBox ed; Gutter gutter; Label lblStatus;
        ToolTip tip = new ToolTip();

        // 훅
        IntPtr kbHook = IntPtr.Zero, msHook = IntPtr.Zero;
        Native.HookProc kbProc, msProc;
        readonly HashSet<int> phys = new HashSet<int>();
        Hotkey hkPlay, hkRec, hkPos;
        List<KeyValuePair<Macro, Hotkey>> macroHotkeys = new List<KeyValuePair<Macro, Hotkey>>();   // 매크로별 단축키 (미리 파싱)

        // 키/위치 입력 받기
        Action<int, bool, bool, bool> captureCb; bool captureCombo; string captureHint;
        string posMode;   // null | click | color

        // 실행
        volatile bool playing; volatile int playLine = -1; volatile int playRep;
        volatile string threadStatus; volatile bool userStopped; volatile bool finishedOk;
        Thread playThread; readonly ManualResetEvent stopEvt = new ManualResetEvent(false);
        Macro playingMacro; bool playInfinite; int playCount; string playDesc = "";
        Macro pendingStart;
        Stopwatch playClock;   // 실행 시작부터 지난 시간 (상태 표시줄)
        IntPtr lastOtherFg = IntPtr.Zero;   // 이 프로그램 말고 마지막으로 쓰던 창
        static readonly uint SelfPid = (uint)Process.GetCurrentProcess().Id;
        readonly Random rnd = new Random();
        volatile string playWaiting;   // 지금 기다리는 이미지 · 색 (상태 표시줄)
        string runImgDir; int runImageTol;
        bool btnHasPos; int btnX, btnY;   // 매크로가 마지막으로 누른 마우스 위치 (일시정지 뒤 같은 곳에서 다시 누르려고)

        // 녹화
        bool recording; List<RecItem> rec = new List<RecItem>(); uint lastT; bool hasLast;
        readonly Dictionary<string, int> openIdx = new Dictionary<string, int>();
        readonly Dictionary<string, uint> openT = new Dictionary<string, uint>();

        // 기타 상태
        int errLine = -1; string errMsg;
        bool parseDirty; int lastEditTick; bool dirty; int dirtyTick; bool loading;
        string tempMsg; Color tempColor; int tempUntil;
        string lastStatus; Color lastStatusColor;
        System.Windows.Forms.Timer timer;

        Macro Cur
        {
            get
            {
                if (store.Macros.Count == 0) store.Macros.Add(DefaultMacro());
                if (store.Selected < 0 || store.Selected >= store.Macros.Count) store.Selected = 0;
                return store.Macros[store.Selected];
            }
        }

        public MainForm()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            AutoScaleMode = AutoScaleMode.None;
            string ui = "Malgun Gothic";
            fUi = new Font(ui, 9.5f); fBold = new Font(ui, 9.5f, FontStyle.Bold); fSmall = new Font(ui, 8.5f);
            fTitle = new Font(ui, 13f, FontStyle.Bold); fBig = new Font(ui, 11f, FontStyle.Bold);
            fCode = new Font("Consolas", 12f); fCodeSmall = new Font("Consolas", 9.5f);

            LoadStore();
            ApplyHotkeys();

            Text = "KeyFlow";
            BackColor = Bg; ForeColor = TextC; Font = fUi;
            ClientSize = new Size(S(960), S(700));
            MinimumSize = new Size(S(930), S(560));
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { Icon = MakeIcon(); }

            BuildUi();
            FitToScreen();
            ApplyEditorKeys();
            RefreshMacroCombo();
            LoadMacroToUi();
            RefreshTargets();
            UpdateButtons();
            TopMost = store.TopMost;

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 50;
            timer.Tick += (s, e) => Tick();
            timer.Start();
        }

        /// 배율이 큰 작은 화면(노트북 150% 등)에서 아래쪽 상태 표시줄이 화면 밖으로 나가지 않게
        void FitToScreen()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
            Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        }

        // ─────────────────────── UI 도우미 ───────────────────────
        Button Btn(string text, Color bg, Color fg, int w, int h, Font f)
        {
            var b = new Button();
            b.Text = text; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0;
            b.BackColor = bg; b.ForeColor = fg; b.Font = f ?? fUi;
            b.FlatAppearance.MouseOverBackColor = Lighten(bg, 0.12f);
            b.FlatAppearance.MouseDownBackColor = Lighten(bg, 0.22f);
            b.Size = new Size(S(w), S(h)); b.Cursor = Cursors.Hand; b.TabStop = false; b.UseVisualStyleBackColor = false;
            return b;
        }

        Button SideBtn(string text, Color bg, int x, int y, int w)
        {
            var b = Btn(text, bg, TextC, w, 32, fUi);
            b.Location = new Point(S(x), S(y));
            b.TextAlign = ContentAlignment.MiddleLeft; b.Padding = new Padding(S(6), 0, 0, 0);
            return b;
        }

        static Color Lighten(Color c, float a)
        {
            return Color.FromArgb(c.R + (int)((255 - c.R) * a), c.G + (int)((255 - c.G) * a), c.B + (int)((255 - c.B) * a));
        }

        void SetBtnColor(Button b, Color bg)
        {
            b.BackColor = bg;
            b.FlatAppearance.MouseOverBackColor = Lighten(bg, 0.12f);
            b.FlatAppearance.MouseDownBackColor = Lighten(bg, 0.22f);
        }

        Label Lbl(string text, Color fg, Font f, int x, int y)
        {
            var l = new Label(); l.Text = text; l.ForeColor = fg; l.Font = f; l.AutoSize = true;
            l.BackColor = Color.Transparent; l.Location = new Point(S(x), S(y));
            return l;
        }

        Panel TextBoxPanel(string initial, int w, bool numeric, out TextBox tbOut)
        {
            var p = new Panel(); p.BackColor = InputC; p.Size = new Size(S(w), S(28));
            var t = new TextBox();
            t.BorderStyle = BorderStyle.None; t.BackColor = InputC; t.ForeColor = TextC; t.Font = fUi;
            t.Text = initial; t.Width = p.Width - S(10); t.Left = S(5);
            t.Top = Math.Max(0, (p.Height - t.PreferredHeight) / 2 + S(1));
            if (numeric)
            {
                t.TextAlign = HorizontalAlignment.Center;
                t.KeyPress += (s, e) => { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true; };
            }
            p.Controls.Add(t);
            p.Click += (s, e) => t.Focus();
            tbOut = t;
            return p;
        }

        ComboBox DarkCombo(int w)
        {
            var c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList; c.FlatStyle = FlatStyle.Flat;
            c.BackColor = InputC; c.ForeColor = TextC; c.Font = fUi; c.Width = S(w);
            return c;
        }

        Form DarkDialog(string title, int w, int h)
        {
            var f = new Form();
            f.Text = title; f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false;
            f.ShowInTaskbar = false; f.StartPosition = FormStartPosition.CenterParent; f.BackColor = Bg; f.ForeColor = TextC;
            f.AutoScaleMode = AutoScaleMode.None; f.Font = fUi; f.ClientSize = new Size(S(w), S(h)); f.TopMost = TopMost;
            f.HandleCreated += (s, e) => DarkTitle(f.Handle);
            return f;
        }

        // ─────────────────────── UI 만들기 ───────────────────────
        void BuildUi()
        {
            tip.InitialDelay = 300; tip.AutoPopDelay = 15000;
            int W = 960;

            // ── 상단 헤더 ──
            var header = new Panel(); header.Dock = DockStyle.Top; header.Height = S(56); header.BackColor = Panel1; header.Width = ClientSize.Width;
            header.Controls.Add(Lbl("KeyFlow", TextC, fTitle, 16, 14));
            cbMacros = DarkCombo(210); cbMacros.Location = new Point(S(166), S(15));
            cbMacros.SelectedIndexChanged += (s, e) =>
            {
                if (loading || cbMacros.SelectedIndex < 0) return;
                SaveEditorToCur();
                store.Selected = cbMacros.SelectedIndex;
                LoadMacroToUi(); MarkDirty();
            };
            cbMacros.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) { e.Handled = true; DeleteMacro(); } };
            header.Controls.Add(cbMacros);
            var bNew = Btn("+ 새로", Chip, TextC, 62, 28, fUi); bNew.Location = new Point(S(384), S(14));
            bNew.Click += (s, e) => NewMacro();
            var bRen = Btn("관리", Chip, TextC, 50, 28, fUi); bRen.Location = new Point(S(450), S(14));
            bRen.Click += (s, e) => ManageMacros();
            tip.SetToolTip(bRen, "매크로 여러 개를 한 번에 지우거나, 순서·이름을 바꿔요");
            var bDup = Btn("복제", Chip, TextC, 50, 28, fUi); bDup.Location = new Point(S(504), S(14));
            bDup.Click += (s, e) => DuplicateMacro();
            var bDel = Btn("삭제", Chip, TextC, 50, 28, fUi); bDel.Location = new Point(S(558), S(14));
            bDel.Click += (s, e) => DeleteMacro();
            btnMacroHot = Btn("", Chip, TextC, 150, 28, fUi); btnMacroHot.Location = new Point(S(616), S(14));
            tip.SetToolTip(btnMacroHot, "이 매크로만 바로 켜고 끄는 단축키예요. 매크로마다 다르게 정할 수 있어요.");
            btnMacroHot.Click += (s, e) => SetMacroHotkey();
            var bSet = Btn("⚙  설정", Chip, TextC, 100, 28, fUi);
            bSet.Location = new Point(S(W - 16 - 100), S(14)); bSet.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bSet.Click += (s, e) => ShowSettings();
            header.Controls.AddRange(new Control[] { bNew, bRen, bDup, bDel, btnMacroHot, bSet });

            // ── 컨트롤 바 ──
            var bar = new Panel(); bar.Dock = DockStyle.Top; bar.Height = S(80); bar.BackColor = Bg; bar.Width = ClientSize.Width;
            btnPlay = Btn("", GreenC, Color.White, 150, 50, fBig); btnPlay.Location = new Point(S(16), S(16));
            btnPlay.Click += (s, e) => { if (playing) StopPlay(); else StartPlay(true); };
            btnRec = Btn("", Chip, RedText, 146, 50, fBig); btnRec.Location = new Point(S(174), S(16));
            btnRec.Click += (s, e) => { if (recording) StopRec(); else StartRec(); };
            bar.Controls.Add(btnPlay); bar.Controls.Add(btnRec);

            bar.Controls.Add(Lbl("녹화할 것", Muted, fSmall, 340, 12));
            btnRecKeys = Btn("키만", Chip, TextC, 58, 30, fUi); btnRecKeys.Location = new Point(S(340), S(34));
            btnRecMouse = Btn("키 + 마우스", Chip, TextC, 92, 30, fUi); btnRecMouse.Location = new Point(S(400), S(34));
            btnRecKeys.Click += (s, e) => { store.RecMouse = false; UpdateButtons(); MarkDirty(); };
            btnRecMouse.Click += (s, e) => { store.RecMouse = true; UpdateButtons(); MarkDirty(); };
            tip.SetToolTip(btnRecMouse, "마우스 클릭과 클릭한 위치도 같이 녹화해요");
            bar.Controls.Add(btnRecKeys); bar.Controls.Add(btnRecMouse);

            bar.Controls.Add(Lbl("반복", Muted, fSmall, 512, 12));
            btnInf = Btn("∞  무한", Chip, TextC, 86, 30, fUi); btnInf.Location = new Point(S(512), S(34));
            btnInf.Click += (s, e) => { Cur.Infinite = !Cur.Infinite; UpdateButtons(); MarkDirty(); };
            tip.SetToolTip(btnInf, "켜면 멈출 때까지 계속 반복해요");
            countBox = TextBoxPanel("1", 52, true, out tbCount); countBox.Location = new Point(S(602), S(35));
            tbCount.TextChanged += (s, e) =>
            {
                if (loading) return;
                int v; Cur.Count = int.TryParse(tbCount.Text, out v) && v > 0 ? v : 1; MarkDirty();
            };
            tbCount.Leave += (s, e) => { if (tbCount.Text != Cur.Count.ToString()) { loading = true; tbCount.Text = Cur.Count.ToString(); loading = false; } };
            tbCount.Enter += (s, e) => { if (Cur.Infinite) { Cur.Infinite = false; UpdateButtons(); MarkDirty(); } };
            bar.Controls.Add(btnInf); bar.Controls.Add(countBox);
            bar.Controls.Add(Lbl("번", Muted, fUi, 658, 40));

            bar.Controls.Add(Lbl("입력 보낼 곳", Muted, fSmall, 690, 12));
            cbTarget = DarkCombo(254); cbTarget.Location = new Point(S(690), S(36)); cbTarget.DropDownWidth = S(460);
            cbTarget.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            cbTarget.DropDown += (s, e) => RefreshTargets();
            cbTarget.SelectedIndexChanged += (s, e) =>
            {
                if (loading) return;
                var it = cbTarget.SelectedItem as TargetItem;
                store.Target = it == null ? "" : it.Proc;
                store.TargetTitle = it == null ? "" : (it.Title ?? "");
                MarkDirty();
                FlashTargetHint();
            };
            bar.Controls.Add(cbTarget);

            // ── 상태 바 ──
            var statusBar = new Panel(); statusBar.Dock = DockStyle.Bottom; statusBar.Height = S(32); statusBar.BackColor = Panel1;
            lblStatus = new Label(); lblStatus.Dock = DockStyle.Fill; lblStatus.ForeColor = Muted; lblStatus.Font = fUi;
            lblStatus.TextAlign = ContentAlignment.MiddleLeft; lblStatus.Padding = new Padding(S(14), 0, 0, 0);
            statusBar.Controls.Add(lblStatus);

            // ── 본문 ──
            var main = new Panel(); main.Dock = DockStyle.Fill; main.BackColor = Bg;
            var side = BuildSidebar();
            var edWrap = new Panel(); edWrap.Dock = DockStyle.Fill; edWrap.BackColor = Bg;
            edWrap.Padding = new Padding(S(16), S(2), S(10), S(14));
            var edBox = new Panel(); edBox.Dock = DockStyle.Fill; edBox.BackColor = EdBg;
            edBox.Padding = new Padding(0, S(10), S(4), S(6));
            gutter = new Gutter(); gutter.Dock = DockStyle.Left; gutter.Width = S(56); gutter.BackColor = EdBg;
            gutter.Font = fCodeSmall; gutter.Fg = Color.FromArgb(80, 88, 102); gutter.Hi = OkText; gutter.Err = RedText;
            ed = new RichTextBox();
            ed.Dock = DockStyle.Fill; ed.BorderStyle = BorderStyle.None; ed.BackColor = EdBg; ed.ForeColor = TextC;
            ed.Font = fCode; ed.AcceptsTab = true; ed.WordWrap = false; ed.DetectUrls = false; ed.HideSelection = false;
            ed.ScrollBars = RichTextBoxScrollBars.Both; ed.LanguageOption = RichTextBoxLanguageOptions.UIFonts;
            ed.TextChanged += (s, e) =>
            {
                if (loading || hlBusy) return;
                SaveEditorToCur(); MarkDirty(); parseDirty = true; lastEditTick = Environment.TickCount; gutter.Invalidate();
                hlDirty = true;
                if (!applying) RecordTyping();
            };
            ed.VScroll += (s, e) => gutter.Invalidate();
            ed.Resize += (s, e) => gutter.Invalidate();
            ed.SelectionChanged += (s, e) =>
            {
                gutter.Invalidate();
                if (!loading && !hlBusy && !applying && editBatch == 0) Hist().UpdateCaret(ed.SelectionStart, ed.SelectionLength);
            };
            ed.KeyDown += EditorKeyDown;
            ed.KeyPress += (s, e) =>
            {
                // 공백만 있는 줄에서 } 를 치면 블록 시작 줄에 맞춰 내어씀
                if (e.KeyChar == '}' && !Native.ImeComposing(ed.Handle) && RunEdit(EditOps.TypeCloseBrace)) e.Handled = true;
            };
            ed.HandleCreated += (s, e) => OnEditorHandleCreated();
            ed.ContextMenuStrip = BuildEditorMenu();
            gutter.Ed = ed;
            edBox.Controls.Add(ed); edBox.Controls.Add(gutter);
            edWrap.Controls.Add(edBox);
            edWrap.Controls.Add(BuildFindBar());
            var edTitle = new Panel(); edTitle.Dock = DockStyle.Top; edTitle.Height = S(26); edTitle.BackColor = Bg;
            lblEdTitle = Lbl("스크립트", Muted, fSmall, 16, 4);
            edTitle.Controls.Add(lblEdTitle);
            main.Controls.Add(edWrap);
            main.Controls.Add(edTitle);
            main.Controls.Add(side);

            Controls.Add(main);
            Controls.Add(statusBar);
            Controls.Add(bar);
            Controls.Add(header);
        }

        Panel BuildSidebar()
        {
            var side = new Panel(); side.Dock = DockStyle.Right; side.Width = S(266); side.BackColor = Panel1; side.AutoScroll = true;
            int x = 16, x2 = 16 + 118, w = 112, wf = 230;

            side.Controls.Add(Lbl("빠른 넣기", TextC, fBold, x, 12));
            var bKey = SideBtn("+ 키 누르기", KeyChip, x, 38, w);
            tip.SetToolTip(bKey, "누른 다음 넣을 키(조합도 가능)를 누르면 press 줄이 들어가요");
            bKey.Click += (s, e) =>
            {
                CancelCapture();
                bKey.Text = "키를 누르세요…";
                BeginCapture(true, "넣을 키를 누르세요 (Ctrl+C 같은 조합, Ctrl 하나만도 돼요) · Esc = 취소", (vk, c, sh, a) =>
                {
                    bKey.Text = "+ 키 누르기";
                    if (vk < 0) return;
                    string name = (c ? "Ctrl+" : "") + (sh ? "Shift+" : "") + (a ? "Alt+" : "") + KeyNames.Name(vk);
                    Batch(() => { InsertLine("press " + name); InsertLine("wait 100"); });
                }, true);
            };
            var bWait = SideBtn("+ 대기", WaitChip, x2, 38, w);
            bWait.Click += (s, e) => InsertLine("wait 100");
            tip.SetToolTip(bWait, "wait 100 = 0.1초 기다리기");

            btnPos = SideBtn("", MouseChip, x, 76, w);
            tip.SetToolTip(btnPos, "누른 다음 클릭할 곳에 마우스를 올리고 단축키를 누르면 click x y 가 들어가요");
            btnPos.Click += (s, e) => { CancelCapture(); posMode = "click"; UpdateButtons(); };
            var bType = SideBtn("+ 글자 입력", KeyChip, x2, 76, w);
            tip.SetToolTip(bType, "채팅 같은 데 글자를 쳐요 (type 안녕하세요)");
            bType.Click += (s, e) =>
            {
                string t = Prompt("글자 입력", "입력할 글자 (채팅 등)", "");
                if (t != null) InsertLine("type " + t);
            };

            var bLoop = SideBtn("+ 반복 블록", Chip, x, 114, w);
            tip.SetToolTip(bLoop, "줄을 선택하고 누르면 그 줄들을 반복으로 감싸요");
            bLoop.Click += (s, e) => WrapBlock("loop 3 {", "loop 0 {    # 0 = 무한");
            var bMore = SideBtn("+ 더보기  ▾", Chip, x2, 114, w);
            bMore.Click += (s, e) => MoreMenu().Show(bMore, new Point(0, bMore.Height));

            side.Controls.AddRange(new Control[] { bKey, bWait, btnPos, bType, bLoop, bMore });

            side.Controls.Add(Lbl("화면 인식", TextC, fBold, x, 162));
            var bImg = SideBtn("+ 이미지 캡처", VisionChip, x, 188, w);
            tip.SetToolTip(bImg, "화면에서 찾을 부분을 드래그해서 저장해요.\n그 이미지가 보이면 클릭하거나, 나타날 때까지 기다리거나, 있을 때만 실행할 수 있어요.");
            bImg.Click += (s, e) => CaptureImage();
            btnColor = SideBtn("", VisionChip, x2, 188, w);
            tip.SetToolTip(btnColor, "누른 다음 확인할 곳에 마우스를 올리고 단축키를 누르면\n그 위치의 색이 맞을 때만 실행하는 if color 블록이 들어가요");
            btnColor.Click += (s, e) => { CancelCapture(); posMode = "color"; UpdateButtons(); };
            var bFolder = SideBtn("이미지 폴더 열기", Chip, x, 226, wf);
            bFolder.Click += (s, e) => { Directory.CreateDirectory(ImgDir); Process.Start("explorer.exe", "\"" + ImgDir + "\""); };
            side.Controls.AddRange(new Control[] { bImg, btnColor, bFolder });

            side.Controls.Add(Lbl("키 한꺼번에 바꾸기", TextC, fBold, x, 274));
            var pFrom = TextBoxPanel("E", 60, false, out tbFrom); pFrom.Location = new Point(S(x), S(300));
            tbFrom.TextAlign = HorizontalAlignment.Center;
            side.Controls.Add(pFrom);
            side.Controls.Add(Lbl("→", Muted, fBold, x + 66, 304));
            var pTo = TextBoxPanel("Q", 60, false, out tbTo); pTo.Location = new Point(S(x + 88), S(300));
            tbTo.TextAlign = HorizontalAlignment.Center;
            side.Controls.Add(pTo);
            var bRep = Btn("바꾸기", Accent, Color.White, 74, 28, fUi); bRep.Location = new Point(S(x + 156), S(300));
            bRep.Click += (s, e) => ReplaceKeys();
            side.Controls.Add(bRep);

            side.Controls.Add(Lbl("도움말", TextC, fBold, x, 348));
            var bHelp = SideBtn("명령어 · 예제 전체 보기", Accent, x, 374, wf);
            bHelp.Click += (s, e) => ShowHelp();
            side.Controls.Add(bHelp);
            var tipLbl = new Label();
            tipLbl.Text = "· 녹화하면 스크립트로 바뀌어요\n· 글자만 고치면 키/시간이 바뀌어요\n· # 뒤는 실행 안 돼요 (메모 · 잠시 끄기)\n· 마우스를 올리면 설명이 나와요";
            tipLbl.Font = fSmall; tipLbl.ForeColor = Muted; tipLbl.AutoSize = true; tipLbl.Location = new Point(S(x), S(418));
            side.Controls.Add(tipLbl);
            return side;
        }

        ContextMenuStrip MoreMenu()
        {
            var m = new ContextMenuStrip();
            m.Items.Add("누른 채로 두기 / 떼기  (down W … up W)", null, (s, e) => Batch(() => { InsertLine("down W"); InsertLine("wait 1000"); InsertLine("up W"); }));
            m.Items.Add("키 조합  (press Ctrl+C)", null, (s, e) => InsertLine("press Ctrl+C"));
            m.Items.Add("오래 누르기  (press E 1000)", null, (s, e) => InsertLine("press E 1000"));
            m.Items.Add("랜덤 대기  (wait 100 300)", null, (s, e) => InsertLine("wait 100 300"));
            m.Items.Add("오른쪽 클릭  (click right)", null, (s, e) => InsertLine("click right"));
            m.Items.Add("마우스 휠  (scroll down 3)", null, (s, e) => InsertLine("scroll down 3"));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("반복 빠져나가기  (break)", null, (s, e) => InsertLine("break"));
            m.Items.Add("매크로 끝내기  (stop)", null, (s, e) => InsertLine("stop"));
            return m;
        }

        void EditorKeyDown(object sender, KeyEventArgs e)
        {
            if ((e.Control && e.KeyCode == Keys.V) || (e.Shift && e.KeyCode == Keys.Insert))
            {
                e.SuppressKeyPress = true; e.Handled = true; PastePlain();
            }
        }

        void PastePlain()
        {
            string t;
            try { t = Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch (ExternalException) { Flash("다른 프로그램이 클립보드를 쓰는 중이에요. 다시 붙여넣어 주세요.", WarnText, 3000); return; }
            if (t.Length > 0) ed.SelectedText = t.Replace("\r\n", "\n").Replace("\t", "    ");
        }

        Icon MakeIcon()
        {
            var bmp = new Bitmap(64, 64);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = new GraphicsPath())
                {
                    int r = 16;
                    path.AddArc(2, 2, r, r, 180, 90); path.AddArc(62 - r, 2, r, r, 270, 90);
                    path.AddArc(62 - r, 62 - r, r, r, 0, 90); path.AddArc(2, 62 - r, r, r, 90, 90);
                    path.CloseFigure();
                    using (var br = new SolidBrush(Accent)) g.FillPath(br, path);
                }
                g.FillPolygon(Brushes.White, new[] { new Point(24, 16), new Point(24, 48), new Point(50, 32) });
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTitle(Handle);
        }

        static void DarkTitle(IntPtr h)
        {
            try { int one = 1; Native.DwmSetWindowAttribute(h, 20, ref one, 4); } catch { }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            kbProc = KbProc;
            kbHook = Native.SetWindowsHookEx(13, kbProc, Native.GetModuleHandle(null), 0);
            if (kbHook == IntPtr.Zero) Flash("단축키 연결에 실패했어요. 프로그램을 다시 켜 주세요.", RedText, 10000);
            CheckScript();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (loadWarning != null)
            {
                string w = loadWarning; loadWarning = null;
                MessageBox.Show(this, w, "KeyFlow", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (recording) StopRec();
            if (playing) { StopPlay(); if (playThread != null) playThread.Join(800); }
            if (kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(kbHook);
            if (msHook != IntPtr.Zero) Native.UnhookWindowsHookEx(msHook);
            SaveEditorToCur();
            SaveBeforeExit(e.CloseReason == CloseReason.UserClosing);
            base.OnFormClosing(e);
        }

    }
}
