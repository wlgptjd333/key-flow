using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace KeyFlow
{
    /// 편집기를 IDE(VS Code · JetBrains)처럼: 단축키, 주석, 줄 편집, 찾기, 되돌리기, 문법 색
    partial class MainForm
    {
        // 색 (어두운 테마)
        static readonly Color HlComment = Color.FromArgb(98, 106, 120);
        static readonly Color HlFlow = Color.FromArgb(199, 146, 234);
        static readonly Color HlCommand = Color.FromArgb(97, 175, 239);
        static readonly Color HlNumber = Color.FromArgb(229, 192, 123);
        static readonly Color HlFile = Color.FromArgb(86, 196, 184);
        static readonly Color HlText = Color.FromArgb(152, 195, 121);

        readonly Dictionary<Macro, EditHistory> histories = new Dictionary<Macro, EditHistory>();
        bool applying, hlBusy, hlDirty; string[] hlLines;
        int editBatch; bool batchFirst;
        List<KeyValuePair<string, Hotkey>> edKeys = new List<KeyValuePair<string, Hotkey>>();
        Panel findBar, replaceRow; TextBox tbFind, tbReplace; Label lblFindCount, lblEdTitle;

        const int EM_SETUNDOLIMIT = 0x452, EM_GETSCROLLPOS = 0x4DD, EM_SETSCROLLPOS = 0x4DE, WM_SETREDRAW = 0x0B;

        // ─────────────────────── 단축키 ───────────────────────
        void ApplyEditorKeys()
        {
            if (store.EditorKeys == null) store.EditorKeys = new Dictionary<string, string>();
            var list = new List<KeyValuePair<string, Hotkey>>();
            foreach (var a in EditorKeys.All)
            {
                var h = Hotkey.Parse(EditorKeys.Get(store.EditorKeys, a.Id));
                if (h != null) list.Add(new KeyValuePair<string, Hotkey>(a.Id, h));
            }
            edKeys = list;
            if (lblEdTitle != null)
            {
                string ck = EdKey("comment");
                lblEdTitle.Text = "스크립트 — 직접 고쳐도 돼요" + (ck.Length > 0 ? "  ·  " + ck + " 줄 잠시 끄기" : "") + "  ·  오른쪽 클릭 = 편집 메뉴";
            }
        }

        string EdKey(string id) { return EditorKeys.Get(store.EditorKeys, id); }

        string EditorActionFor(int vk, bool c, bool s, bool a)
        {
            foreach (var kv in edKeys) if (kv.Value.Matches(vk, c, s, a)) return kv.Key;
            return null;
        }

        /// 편집 동작은 편집기에 커서가 있을 때만, 매크로 넘기기 · 찾기 · 저장은 창 어디서나
        static bool IsWindowAction(string id)
        {
            return id == "nextMacro" || id == "prevMacro" || id == "save" || id == "find" || id == "replace" || id == "gotoLine";
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            try { if (HandleEditorKey(keyData)) return true; }
            catch (Exception ex) { Flash("편집 중 오류: " + ex.Message, RedText, 4000); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        bool HandleEditorKey(Keys keyData)
        {
            if (ed == null || captureCb != null) return false;
            Keys code = keyData & Keys.KeyCode;
            bool c = (keyData & Keys.Control) != 0, s = (keyData & Keys.Shift) != 0, a = (keyData & Keys.Alt) != 0;
            bool inEd = ed.Focused;
            bool inFind = findBar != null && findBar.Visible && (tbFind.Focused || tbReplace.Focused);
            if (inEd && Native.ImeComposing(ed.Handle)) return false;   // 한글 조합 중에는 손대지 않음

            if (code == Keys.Escape && findBar.Visible && (inEd || inFind)) { CloseFind(); return true; }
            if (inFind && code == Keys.Enter && !c && !a)
            {
                if (tbReplace.Focused && !s) ReplaceOne(); else FindStep(!s);
                return true;
            }

            string id = EditorActionFor((int)code, c, s, a);
            if (id != null && (inEd || (IsWindowAction(id) && (inFind || ContainsFocus))))
            {
                RunAction(id);
                return true;
            }
            if (!inEd) return false;

            if (code == Keys.Tab && !c && !a)
            {
                if (s) RunEdit(EditOps.Outdent); else RunEdit(EditOps.IndentOrTab);
                return true;
            }
            if (code == Keys.Enter && !c && !a) { RunEdit(EditOps.SmartEnter); return true; }   // Shift+Enter 도 보통 줄바꿈으로
            if (code == Keys.Z && c && s && !a) { DoRedo(); return true; }
            // RichTextBox 의 서식 단축키(Ctrl+E 가운데 정렬, Ctrl+B 굵게, Ctrl+1 줄 간격 …)는 스크립트를 망가뜨려서 막음
            if (c && !a && !IsPlainEditKey(code)) return true;
            return false;
        }

        static bool IsPlainEditKey(Keys k)
        {
            switch (k)
            {
                case Keys.C: case Keys.X: case Keys.V: case Keys.A: case Keys.Z: case Keys.Y:
                case Keys.Insert: case Keys.Delete: case Keys.Back:
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown:
                case Keys.ControlKey: case Keys.ShiftKey: case Keys.Menu:
                    return true;
            }
            return false;
        }

        void RunAction(string id)
        {
            switch (id)
            {
                case "comment": RunEdit(EditOps.ToggleComment); break;
                case "runLines": RunLines(); break;
                case "undo": DoUndo(); break;
                case "redo": DoRedo(); break;
                case "duplicate": RunEdit(EditOps.DuplicateLines); break;
                case "deleteLine": RunEdit(EditOps.DeleteLines); break;
                case "moveUp": RunEdit(st => EditOps.MoveLines(st, true)); break;
                case "moveDown": RunEdit(st => EditOps.MoveLines(st, false)); break;
                case "newLine": RunEdit(EditOps.NewLineBelow); break;
                case "find": OpenFind(false); break;
                case "replace": OpenFind(true); break;
                case "gotoLine": GoToLinePrompt(); break;
                case "nextMacro": SwitchMacro(1); break;
                case "prevMacro": SwitchMacro(-1); break;
                case "save": SaveEditorToCur(); if (SaveStore()) Flash("✓ 저장했어요 (고칠 때마다 자동으로도 저장돼요)", OkText, 2500); break;
            }
        }

        // ─────────────────────── 편집 적용 · 되돌리기 ───────────────────────
        EditState EdState() { return new EditState(ed.Text, ed.SelectionStart, ed.SelectionLength); }

        EditHistory Hist()
        {
            EditHistory h;
            if (!histories.TryGetValue(Cur, out h)) { h = new EditHistory(ed.Text); histories[Cur] = h; }
            return h;
        }

        /// 바뀐 부분만 바꿔서 화면이 튀지 않게
        void ApplyState(EditState st)
        {
            string old = ed.Text;
            int at, rem; string ins;
            EditOps.Diff(old, st.Text, out at, out rem, out ins);
            applying = true;
            try
            {
                if (rem > 0 || ins.Length > 0) { ed.Select(at, rem); ed.SelectedText = ins; }
                int start = Math.Min(Math.Max(0, st.Start), ed.TextLength);
                ed.Select(start, Math.Max(0, Math.Min(st.Length, ed.TextLength - start)));
            }
            finally { applying = false; }
            Highlight(false);
        }

        /// 편집 동작 하나 실행 + 되돌리기 기록. 할 게 없으면 false
        bool RunEdit(Func<EditState, EditState> op)
        {
            var st = op(EdState());
            if (st == null) return false;
            Hist();   // 바꾸기 전 상태가 기록에 있게
            ApplyState(st);
            Hist().Record(ed.Text, ed.SelectionStart, ed.SelectionLength, Environment.TickCount, false);
            return true;
        }

        void RecordTyping()
        {
            bool merge = editBatch > 0 && !batchFirst;
            if (editBatch > 0) batchFirst = false;
            Hist().Record(ed.Text, ed.SelectionStart, ed.SelectionLength, Environment.TickCount, merge);
        }

        /// 버튼 하나가 여러 줄을 넣을 때 되돌리기 한 번에 되돌아가게
        void Batch(Action a)
        {
            editBatch++;
            if (editBatch == 1) batchFirst = true;
            try { a(); }
            finally
            {
                editBatch--;
                if (editBatch == 0) { Hist().UpdateCaret(ed.SelectionStart, ed.SelectionLength); Highlight(false); }
            }
        }

        void DoUndo()
        {
            var h = Hist();
            if (h.Text != ed.Text) h.Record(ed.Text, ed.SelectionStart, ed.SelectionLength, Environment.TickCount, false);
            var st = h.Undo();
            if (st == null) { Flash("더 되돌릴 게 없어요", Muted, 1500); return; }
            ApplyState(st);
        }

        void DoRedo()
        {
            var st = Hist().Redo();
            if (st == null) { Flash("다시 실행할 게 없어요", Muted, 1500); return; }
            ApplyState(st);
        }

        void OnEditorHandleCreated()
        {
            Native.SendMessage(ed.Handle, EM_SETUNDOLIMIT, IntPtr.Zero, IntPtr.Zero);   // 되돌리기는 우리가 직접 (색칠이 기록을 어지럽히지 않게)
            hlLines = null; hlDirty = true;
        }

        /// 매크로를 화면에 올린 뒤: 그 매크로의 되돌리기 기록과 커서 자리를 이어서
        void RestoreEditorState()
        {
            EditHistory h;
            if (histories.TryGetValue(Cur, out h) && h.Text == ed.Text)
            {
                var c = h.Current;
                int start = Math.Min(c.Start, ed.TextLength);
                ed.Select(start, Math.Min(c.Length, ed.TextLength - start));
                ed.ScrollToCaret();
            }
            else histories[Cur] = new EditHistory(ed.Text);
            hlLines = null;
            Highlight(true);
        }

        // ─────────────────────── 문법 색 ───────────────────────
        static Color TokColor(Tok k)
        {
            switch (k)
            {
                case Tok.Comment: return HlComment;
                case Tok.Flow: return HlFlow;
                case Tok.Command: return HlCommand;
                case Tok.Number: return HlNumber;
                case Tok.File: return HlFile;
                case Tok.Text: return HlText;
            }
            return TextC;
        }

        /// 바뀐 줄만 다시 칠함 (full = 전부)
        void Highlight(bool full)
        {
            hlDirty = false;
            if (ed == null) return;
            if (!ed.IsHandleCreated) { hlDirty = true; hlLines = null; return; }
            string t = ed.Text;
            if (t.Length > 100000) return;
            if (Native.ImeComposing(ed.Handle)) { hlDirty = true; return; }   // 한글 조합이 끝나면 칠함

            var lines = t.Split('\n');
            int a = 0, b = 0;
            if (!full && hlLines != null)
            {
                while (a < lines.Length && a < hlLines.Length && lines[a] == hlLines[a]) a++;
                while (b < lines.Length - a && b < hlLines.Length - a && lines[lines.Length - 1 - b] == hlLines[hlLines.Length - 1 - b]) b++;
                if (a + b >= lines.Length) { hlLines = lines; return; }
            }
            else { a = 0; b = 0; }

            hlBusy = true;
            var sp = new Native.POINT();
            Native.SendMessage(ed.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref sp);
            int ss = ed.SelectionStart, sl = ed.SelectionLength;
            Native.SendMessage(ed.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            try
            {
                int off = 0;
                for (int i = 0; i < a; i++) off += lines[i].Length + 1;
                int last = lines.Length - 1 - b;
                int end = off; for (int i = a; i <= last; i++) end += lines[i].Length + (i < lines.Length - 1 ? 1 : 0);
                ed.Select(off, Math.Max(0, Math.Min(end, t.Length) - off)); ed.SelectionColor = TextC;
                for (int i = a; i <= last; i++)
                {
                    foreach (var s in Highlighter.Line(lines[i])) { ed.Select(off + s.Start, s.Length); ed.SelectionColor = TokColor(s.Kind); }
                    off += lines[i].Length + 1;
                }
                ed.Select(ss, sl);
                hlLines = lines;
            }
            finally
            {
                Native.SendMessage(ed.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref sp);
                Native.SendMessage(ed.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                ed.Invalidate();
                hlBusy = false;
            }
        }

        // ─────────────────────── 매크로 넘기기 · 줄 이동 ───────────────────────
        void SwitchMacro(int d)
        {
            int n = store.Macros.Count;
            if (n < 2) { Flash("매크로가 하나뿐이에요", Muted, 1500); return; }
            SaveEditorToCur();
            store.Selected = ((store.Selected + d) % n + n) % n;
            RefreshMacroCombo(); LoadMacroToUi(); MarkDirty();
            ed.Focus();
            Flash("→ " + Cur.Name + "   (" + (store.Selected + 1) + " / " + n + ")", TextC, 1500);
        }

        void GoToLinePrompt()
        {
            int count = ed.GetLineFromCharIndex(ed.TextLength) + 1;
            int cur = ed.GetLineFromCharIndex(ed.SelectionStart) + 1;
            string s = Prompt("줄로 이동", "줄 번호 (1 ~ " + count + ")", cur.ToString());
            int n;
            if (s == null || !int.TryParse(s, out n)) return;
            GoToLine(Math.Max(1, Math.Min(count, n)) - 1);
        }

        // ─────────────────────── 찾기 · 바꾸기 ───────────────────────
        Panel BuildFindBar()
        {
            findBar = new Panel(); findBar.Dock = DockStyle.Top; findBar.Height = S(42); findBar.BackColor = Panel1; findBar.Visible = false;
            var pFind = TextBoxPanel("", 220, false, out tbFind); pFind.Location = new Point(S(10), S(7));
            lblFindCount = Lbl("", Muted, fSmall, 238, 13);
            var bPrev = Btn("▲", Chip, TextC, 30, 28, fUi); bPrev.Location = new Point(S(300), S(7));
            var bNext = Btn("▼", Chip, TextC, 30, 28, fUi); bNext.Location = new Point(S(334), S(7));
            tip.SetToolTip(bPrev, "이전 (Shift+Enter)"); tip.SetToolTip(bNext, "다음 (Enter)");
            bPrev.Click += (s, e) => FindStep(false);
            bNext.Click += (s, e) => FindStep(true);
            var bClose = Btn("✕", Panel1, Muted, 30, 28, fUi); bClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bClose.Location = new Point(findBar.Width - S(40), S(7));
            tip.SetToolTip(bClose, "닫기 (Esc)");
            bClose.Click += (s, e) => CloseFind();
            tbFind.TextChanged += (s, e) => FindIncremental();

            replaceRow = new Panel(); replaceRow.Location = new Point(0, S(40)); replaceRow.Size = new Size(S(500), S(36)); replaceRow.BackColor = Panel1;
            var pRep = TextBoxPanel("", 220, false, out tbReplace); pRep.Location = new Point(S(10), S(2));
            var bRep = Btn("바꾸기", Chip, TextC, 64, 28, fUi); bRep.Location = new Point(S(238), S(2));
            var bAll = Btn("모두 바꾸기", Chip, TextC, 92, 28, fUi); bAll.Location = new Point(S(306), S(2));
            tip.SetToolTip(bRep, "지금 찾은 것을 바꾸고 다음으로 (Enter)");
            bRep.Click += (s, e) => ReplaceOne();
            bAll.Click += (s, e) => ReplaceAllFind();
            replaceRow.Controls.AddRange(new Control[] { pRep, bRep, bAll });

            findBar.Controls.AddRange(new Control[] { pFind, lblFindCount, bPrev, bNext, bClose, replaceRow });
            return findBar;
        }

        void OpenFind(bool replace)
        {
            replaceRow.Visible = replace;
            findBar.Height = S(replace ? 80 : 42);
            findBar.Visible = true;
            string sel = ed.SelectedText;
            if (sel.Length > 0 && sel.IndexOf('\n') < 0) tbFind.Text = sel;
            tbFind.Focus(); tbFind.SelectAll();
            UpdateFindCount();
        }

        void CloseFind()
        {
            findBar.Visible = false;
            ed.Focus();
        }

        void FindIncremental()
        {
            string q = tbFind.Text;
            if (q.Length == 0) { UpdateFindCount(); return; }
            int i = EditOps.FindNext(ed.Text, q, ed.SelectionStart, true);
            if (i >= 0) { ed.Select(i, q.Length); ed.ScrollToCaret(); }
            UpdateFindCount();
        }

        void FindStep(bool forward)
        {
            string q = tbFind.Text;
            if (q.Length == 0) { tbFind.Focus(); return; }
            int from = forward ? ed.SelectionStart + ed.SelectionLength : ed.SelectionStart;
            int i = EditOps.FindNext(ed.Text, q, from, forward);
            if (i >= 0) { ed.Select(i, q.Length); ed.ScrollToCaret(); }
            UpdateFindCount();
        }

        void UpdateFindCount()
        {
            string q = tbFind.Text, t = ed.Text;
            int n = EditOps.CountMatches(t, q);
            if (q.Length == 0) lblFindCount.Text = "";
            else if (n == 0) { lblFindCount.Text = "없음"; lblFindCount.ForeColor = RedText; }
            else
            {
                int k = ed.SelectionLength == q.Length ? EditOps.MatchIndex(t, q, ed.SelectionStart) : 0;
                lblFindCount.Text = (k > 0 ? k + " / " : "") + n + "개"; lblFindCount.ForeColor = Muted;
            }
        }

        void ReplaceOne()
        {
            string q = tbFind.Text, r = tbReplace.Text;
            if (q.Length == 0) return;
            if (ed.SelectionLength == q.Length && string.Equals(ed.SelectedText, q, StringComparison.OrdinalIgnoreCase))
            {
                RunEdit(st => new EditState(st.Text.Substring(0, st.Start) + r + st.Text.Substring(st.End), st.Start + r.Length, 0));
            }
            FindStep(true);
        }

        void ReplaceAllFind()
        {
            string q = tbFind.Text;
            if (q.Length == 0) return;
            int n = 0;
            RunEdit(st =>
            {
                string nt = EditOps.ReplaceAll(st.Text, q, tbReplace.Text, out n);
                return n == 0 ? null : new EditState(nt, Math.Min(st.Start, nt.Length), 0);
            });
            UpdateFindCount();
            if (n == 0) Flash("'" + q + "' 이(가) 없어요", WarnText, 2500);
            else Flash("✓ " + n + "곳 바꿨어요 (" + DisplayKey(EdKey("undo")) + " 로 되돌리기)", OkText, 3500);
        }

        static string DisplayKey(string k) { return string.IsNullOrEmpty(k) ? "없음" : k; }

        // ─────────────────────── 오른쪽 클릭 메뉴 ───────────────────────
        ContextMenuStrip BuildEditorMenu()
        {
            var m = new ContextMenuStrip();
            m.Items.Add("…");
            m.Opening += (s, e) =>
            {
                m.Items.Clear();
                m.Items.Add(MenuItem("실행 취소", EdKey("undo"), DoUndo));
                m.Items.Add(MenuItem("다시 실행", EdKey("redo"), DoRedo));
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(MenuItem("잘라내기", "Ctrl+X", () => ed.Cut()));
                m.Items.Add(MenuItem("복사", "Ctrl+C", () => ed.Copy()));
                m.Items.Add(MenuItem("붙여넣기", "Ctrl+V", PastePlain));
                m.Items.Add(MenuItem("모두 선택", "Ctrl+A", () => ed.SelectAll()));
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(MenuItem("고른 줄만 한 번 실행", EdKey("runLines"), RunLines));
                m.Items.Add(MenuItem("줄 잠시 끄기 / 켜기 (주석)", EdKey("comment"), () => RunEdit(EditOps.ToggleComment)));
                m.Items.Add(MenuItem("줄 복제", EdKey("duplicate"), () => RunEdit(EditOps.DuplicateLines)));
                m.Items.Add(MenuItem("줄 삭제", EdKey("deleteLine"), () => RunEdit(EditOps.DeleteLines)));
                m.Items.Add(MenuItem("대기 시간 빠르게 · 느리게…", "", ScaleWaitsPrompt));
                m.Items.Add(MenuItem("찾기 · 바꾸기", EdKey("replace"), () => OpenFind(true)));
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(MenuItem("스크립트 전체 복사", "", CopyAll));
                m.Items.Add(MenuItem("편집기 단축키 바꾸기…", "", () => ShowEditorKeys(this)));
                e.Cancel = false;
            };
            return m;
        }

        void ScaleWaitsPrompt()
        {
            string s = Prompt("대기 시간 바꾸기", (ed.SelectionLength > 0 ? "고른 줄의" : "전체") + " 대기 시간을 몇 %로?  (50 = 절반, 200 = 두 배)", "50");
            if (s == null) return;
            int pct, n = 0;
            if (!int.TryParse(s.TrimEnd('%', ' '), out pct) || pct < 1 || pct > 10000) { Flash("1 ~ 10000 사이의 숫자로 써 주세요", WarnText, 3000); return; }
            RunEdit(st => EditOps.ScaleWaits(st, pct, out n));
            if (n == 0) Flash("바꿀 대기 시간이 없어요", WarnText, 3000);
            else Flash("✓ wait " + n + "줄을 " + pct + "% 로 바꿨어요 (" + DisplayKey(EdKey("undo")) + " 로 되돌리기)", OkText, 4000);
        }

        void CopyAll()
        {
            if (ed.TextLength == 0) return;
            try { Clipboard.SetText(ed.Text.Replace("\n", "\r\n")); }
            catch (ExternalException) { Flash("다른 프로그램이 클립보드를 쓰는 중이에요. 다시 해 주세요.", WarnText, 3000); return; }
            Flash("스크립트를 복사했어요", OkText, 2500);
        }

        ToolStripMenuItem MenuItem(string text, string keys, Action act)
        {
            var it = new ToolStripMenuItem(text, null, (s, e) => act());
            if (!string.IsNullOrEmpty(keys)) { it.ShortcutKeyDisplayString = keys; it.ShowShortcutKeys = true; }
            return it;
        }

        // ─────────────────────── 편집기 단축키 설정 창 ───────────────────────
        void ShowEditorKeys(IWin32Window owner)
        {
            int n = EditorKeys.All.Length, top = 46, rowH = 34;
            int h = top + n * rowH + 96;
            var f = DarkDialog("편집기 단축키", 470, h);
            f.Controls.Add(Lbl("칸을 누른 다음 새 키를 누르세요  ·  Backspace = 없애기  ·  Esc = 취소", Muted, fSmall, 18, 14));
            var buttons = new Dictionary<string, Button>();
            for (int i = 0; i < n; i++)
            {
                var act = EditorKeys.All[i];
                int y = top + i * rowH;
                f.Controls.Add(Lbl(act.Label, TextC, fUi, 18, y + 6));
                var b = Btn(DisplayKey(EdKey(act.Id)), InputC, TextC, 180, 30, fBold); b.Location = new Point(S(270), S(y));
                buttons[act.Id] = b;
                string id = act.Id;
                b.Click += (s, e) => CaptureEditorKey(f, id, b);
                f.Controls.Add(b);
            }
            int yb = top + n * rowH;
            f.Controls.Add(Lbl("항상: Tab · Shift+Tab 들여쓰기  ·  Enter 자동 들여쓰기  ·  Ctrl+Shift+Z 다시 실행", Muted, fSmall, 18, yb + 6));
            var reset = Btn("모두 기본값으로", Chip, TextC, 130, 34, fUi); reset.Location = new Point(S(18), S(yb + 40));
            reset.Click += (s, e) =>
            {
                store.EditorKeys.Clear(); ApplyEditorKeys(); MarkDirty();
                foreach (var kv in buttons) kv.Value.Text = DisplayKey(EdKey(kv.Key));
            };
            var close = Btn("닫기", Accent, Color.White, 100, 34, fUi); close.Location = new Point(S(350), S(yb + 40));
            close.DialogResult = DialogResult.OK;
            f.Controls.Add(reset); f.Controls.Add(close); f.AcceptButton = close;
            f.FormClosed += (s, e) => CancelCapture();
            f.ShowDialog(owner);
            f.Dispose();
        }

        void CaptureEditorKey(Form f, string id, Button b)
        {
            CancelCapture();
            b.Text = "키를 누르세요…"; SetBtnColor(b, Accent);
            BeginCapture(true, "새 단축키를 누르세요 · Backspace = 없애기 · Esc = 취소", (vk, c, sh, a) =>
            {
                SetBtnColor(b, InputC);
                if (vk < 0) { b.Text = DisplayKey(EdKey(id)); return; }
                string hk;
                if (vk == 0x08 && !c && !sh && !a) hk = "";
                else
                {
                    bool typingKey = (vk >= 0x30 && vk <= 0x5A) || vk == 0x20 || vk == 0x0D || vk == 0x09 || vk == 0x08 || (vk >= 0xBA && vk <= 0xE2) || (vk >= 0x60 && vk <= 0x6F)
                                     || (vk >= 0x21 && vk <= 0x28) || vk == 0x2E || vk == 0x2D;
                    if (typingKey && !c && !a)
                    {
                        MessageBox.Show(f, "글자를 칠 때 쓰는 키예요. Ctrl 이나 Alt 와 같이 눌러 주세요.", "편집기 단축키", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        b.Text = DisplayKey(EdKey(id)); return;
                    }
                    hk = Hotkey.Format(vk, c, sh, a);
                    var other = EditorKeys.Owner(store.EditorKeys, hk, id);
                    string owner = other != null ? "편집기: " + other.Label : GlobalHotkeyOwner(hk, null);
                    if (owner != null)
                    {
                        MessageBox.Show(f, hk + " 는 이미 '" + owner + "' 에 쓰고 있어요.", "편집기 단축키", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        b.Text = DisplayKey(EdKey(id)); return;
                    }
                }
                EditorKeys.Set(store.EditorKeys, id, hk);
                ApplyEditorKeys(); MarkDirty();
                b.Text = DisplayKey(EdKey(id));
            });
        }

        /// 도움말 끝에 붙는 편집기 단축키 목록 (바꾼 키 반영)
        string EditorHelp()
        {
            var sb = new StringBuilder();
            sb.Append("\n\n■ 편집기 단축키  (설정 → 편집기 단축키 에서 바꿔요)\n");
            foreach (var a in EditorKeys.All)
            {
                string k = DisplayKey(EdKey(a.Id));
                sb.Append(k.PadRight(19)).Append(a.Label).Append('\n');
            }
            sb.Append("Tab / Shift+Tab     들여쓰기 / 내어쓰기 (여러 줄 선택 가능)\n");
            sb.Append("Enter               윗줄 들여쓰기 이어받기, { 뒤면 } 까지 자동");
            sb.Append("\n\n줄 잠시 끄기: 줄 앞에 # 를 붙여서 실행되지 않게 해요. 한 번 더 누르면 다시 켜져요.\n");
            sb.Append("loop … { 나 if … { 줄에서 누르면 그 블록 전체를 같이 끄고 켜요.");
            return sb.ToString();
        }
    }
}
