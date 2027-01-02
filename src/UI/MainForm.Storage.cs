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
        // ─────────────────────── 저장 ───────────────────────
        static Macro DefaultMacro()
        {
            var m = new Macro();
            m.Name = "예제 · 키 반복";
            m.Infinite = true;
            m.Script =
                "# E F R Q 를 차례로 누르고 무한 반복해요\n" +
                "# 키를 바꾸려면 글자만 고치면 돼요 (예: press E → press T)\n" +
                "press E\nwait 100\n" +
                "press F\nwait 100\n" +
                "press R\nwait 100\n" +
                "press Q\nwait 100\n";
            return m;
        }

        string loadWarning;   // 저장 파일이 깨져 있었을 때 시작하면서 보여 줄 안내

        void LoadStore()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyFlow");
            var candidates = new[] { Path.Combine(exeDir, "KeyFlow.json"), Path.Combine(appData, "KeyFlow.json") };
            store = null; storePath = null;
            string brokenPath = null;
            foreach (var p in StoreFile.NewestFirst(candidates))
            {
                string err; bool busy;
                var s = StoreFile.Read(p, out err, out busy);
                if (s != null) { store = s; storePath = p; break; }
                if (busy)
                {
                    // 멀쩡한 매크로 파일을 못 연 것뿐이니, 빈 설정으로 시작해서 덮어쓰지 않고 끝냄
                    MessageBox.Show("다른 프로그램이 매크로 파일을 쓰고 있어서 열 수 없어요. 잠시 뒤에 다시 켜 주세요.\n매크로는 그대로 있어요.\n\n" + p + "\n\n이유: " + err,
                        "KeyFlow", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    Environment.Exit(1);
                }
                if (err == null || brokenPath != null) continue;   // 파일 없음
                // 깨진 파일: 빈 설정으로 덮어쓰기 전에 백업해 두고 알려 줌
                brokenPath = p;
                string bak = StoreFile.Backup(p);
                loadWarning = "저장 파일(KeyFlow.json)을 읽을 수 없어서 새로 시작했어요.\n\n" +
                    (bak != null ? "원래 파일은 아래에 백업해 뒀어요:\n" + bak : "원래 파일을 백업하지 못했어요:\n" + p) +
                    "\n\n이유: " + err;
            }
            if (store == null) { store = new Store(); storePath = brokenPath ?? candidates[0]; }
            if (store.Macros == null) store.Macros = new List<Macro>();
            store.Macros.RemoveAll(m => m == null);
            if (store.Macros.Count == 0) store.Macros.Add(DefaultMacro());
            foreach (var m in store.Macros)
            {
                if (m.Script == null) m.Script = "";
                if (m.Name == null) m.Name = "매크로";
                if (m.Hotkey == null) m.Hotkey = "";
                if (m.Count <= 0) { m.Count = 1; m.Infinite = true; }   // 예전 버전은 횟수 0 = 무한이었음
            }
            if (store.Target == null) store.Target = "";
            if (store.TargetTitle == null) store.TargetTitle = "";
            if (string.IsNullOrEmpty(store.HotPlay)) store.HotPlay = "F6";
            if (string.IsNullOrEmpty(store.HotRec)) store.HotRec = "F8";
            if (string.IsNullOrEmpty(store.HotPos)) store.HotPos = "F9";
            if (store.DefaultHold <= 0) store.DefaultHold = 50;
            if (store.ImageTol < 0 || store.ImageTol > 255) store.ImageTol = 30;
        }

        /// 저장했으면 true. 파일이 잠깐 막혀 있으면 false 이고, 몇 초 뒤 자동으로 다시 저장함.
        bool SaveStore()
        {
            string json = StoreFile.Serialize(store);
            try { StoreFile.Write(storePath, json); dirty = false; return true; }
            catch { }
            if (!StoreFile.CanWriteFolder(Path.GetDirectoryName(storePath)))
            {
                // 폴더에 아예 쓸 수 없음 (Program Files 등) → AppData 에 저장
                try
                {
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyFlow");
                    Directory.CreateDirectory(dir);
                    string p = Path.Combine(dir, "KeyFlow.json");
                    StoreFile.Write(p, json);
                    storePath = p; dirty = false; return true;
                }
                catch { }
            }
            dirty = true; dirtyTick = Environment.TickCount + 2300;   // 3초 뒤에 다시
            Flash("⚠ 저장 파일이 잠겨 있어 아직 저장하지 못했어요. 자동으로 다시 저장할게요.", WarnText, 4000);
            return false;
        }

        /// 끌 때: 잠깐 막힌 거면 기다렸다가 저장하고, 그래도 안 되면 알려 줌
        void SaveBeforeExit(bool canAsk)
        {
            while (true)
            {
                for (int i = 0; i < 8; i++)
                {
                    if (SaveStore()) return;
                    Thread.Sleep(200);
                }
                if (!canAsk) return;
                if (MessageBox.Show(this, "매크로를 저장하지 못했어요. 다른 프로그램이 파일을 쓰고 있는 것 같아요.\n지금 끄면 마지막에 고친 내용이 사라져요.\n\n" + storePath,
                    "KeyFlow", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return;
            }
        }

        void MarkDirty() { dirty = true; dirtyTick = Environment.TickCount; }

        /// 편집기에 올라와 있는 매크로에 저장. 목록에서 고른 매크로(Cur)가 그 사이 바뀌었어도 다른 매크로를 덮어쓰지 않음
        void SaveEditorToCur() { if (ed != null && edMacro != null) edMacro.Script = ed.Text; }
        Macro edMacro;

        // ─────────────────────── 매크로 목록 ───────────────────────
        void RefreshMacroCombo()
        {
            loading = true;
            cbMacros.Items.Clear();
            foreach (var m in store.Macros) cbMacros.Items.Add(m.Name + (string.IsNullOrEmpty(m.Hotkey) ? "" : "   [" + m.Hotkey + "]"));
            cbMacros.SelectedIndex = store.Selected < store.Macros.Count ? store.Selected : 0;
            loading = false;
        }

        void LoadMacroToUi()
        {
            loading = true;
            edMacro = Cur;
            ed.Text = Cur.Script.Replace("\r\n", "\n");
            ed.SelectAll(); ed.SelectionFont = fCode; ed.Select(0, 0);
            ed.ClearUndo();
            RestoreEditorState();
            tbCount.Text = Cur.Count.ToString();
            loading = false;
            errLine = -1; errMsg = null; parseDirty = true;
            lastEditTick = Environment.TickCount - 1000;   // 바로 검사. 0 으로 두면 PC 를 25일 넘게 켜 뒀을 때(TickCount 가 음수) 검사하지 않음
            UpdateButtons();
            gutter.Invalidate();
        }

        void SelectMacro(Macro m)
        {
            int idx = store.Macros.IndexOf(m);
            if (idx < 0 || idx == store.Selected) return;
            SaveEditorToCur();
            store.Selected = idx;
            RefreshMacroCombo(); LoadMacroToUi(); MarkDirty();
        }

        void NewMacro()
        {
            string name = Prompt("새 매크로", "매크로 이름", "매크로 " + (store.Macros.Count + 1));
            if (name == null) return;
            SaveEditorToCur();
            var m = new Macro(); m.Name = name; m.Infinite = true;
            m.Script = "# " + name + "\npress E\nwait 100\n";
            store.Macros.Add(m); store.Selected = store.Macros.Count - 1;
            RefreshMacroCombo(); LoadMacroToUi(); MarkDirty();
        }

        void DuplicateMacro()
        {
            SaveEditorToCur();
            var src = Cur;
            var m = new Macro(); m.Name = src.Name + " 복사본"; m.Script = src.Script; m.Infinite = src.Infinite; m.Count = src.Count;
            store.Macros.Insert(store.Selected + 1, m); store.Selected++;
            RefreshMacroCombo(); LoadMacroToUi(); MarkDirty();
        }

        void DeleteMacro()
        {
            var target = Cur;   // 묻는 동안 매크로 단축키로 다른 매크로가 열려도 물어본 것만 지움
            if (playing && playingMacro == target) { Flash("실행 중인 매크로는 지울 수 없어요", WarnText, 3000); return; }
            if (MessageBox.Show(this, "'" + target.Name + "' 매크로를 지울까요?\n('관리' 창에서 되돌릴 수 있어요)", "삭제", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (playing && playingMacro == target) { Flash("실행 중인 매크로는 지울 수 없어요", WarnText, 3000); return; }
            SaveEditorToCur();
            Macro now = Cur;
            int at = store.Macros.IndexOf(target);
            if (at < 0) return;
            store.Macros.RemoveAt(at);
            RememberDeleted(new List<KeyValuePair<int, Macro>> { new KeyValuePair<int, Macro>(at, target) });
            ApplyHotkeys();
            if (store.Macros.Count == 0) store.Macros.Add(DefaultMacro());
            int idx = store.Macros.IndexOf(now);
            store.Selected = idx >= 0 ? idx : Math.Min(at, store.Macros.Count - 1);
            RefreshMacroCombo(); LoadMacroToUi(); MarkDirty();
        }

        // 지운 매크로 (한 번에 지운 묶음마다 원래 자리와 함께). 프로그램을 끌 때까지 관리 창에서 되돌릴 수 있음
        readonly List<List<KeyValuePair<int, Macro>>> deleted = new List<List<KeyValuePair<int, Macro>>>();

        void RememberDeleted(List<KeyValuePair<int, Macro>> batch)
        {
            deleted.Add(batch);
            if (deleted.Count > 20) deleted.RemoveAt(0);
        }

        /// 매크로 관리 창: 여러 개 골라서 지우기(Delete → Enter), 되돌리기, 순서·이름 바꾸기
        void ManageMacros()
        {
            if (recording) { Flash("녹화를 끝낸 다음 열 수 있어요", WarnText, 3000); return; }
            SaveEditorToCur();
            Macro keep = Cur;
            bool changed = false; int removed = 0;
            Button bUndo = null;

            var f = DarkDialog("매크로 관리", 520, 440);
            f.Controls.Add(Lbl("Ctrl/Shift+클릭으로 여러 개 · Delete 지우기 · Ctrl+Z 되돌리기", Muted, fSmall, 16, 10));
            var lb = new ListBox();
            lb.SelectionMode = SelectionMode.MultiExtended; lb.BorderStyle = BorderStyle.None; lb.IntegralHeight = false;
            lb.BackColor = InputC; lb.ForeColor = TextC; lb.Font = fUi;
            lb.Location = new Point(S(16), S(34)); lb.Size = new Size(S(340), S(390));
            f.Controls.Add(lb);

            Func<List<Macro>> selected = () =>
            {
                var list = new List<Macro>();
                foreach (int i in lb.SelectedIndices) if (i >= 0 && i < store.Macros.Count) list.Add(store.Macros[i]);
                return list;
            };
            Action<IEnumerable<Macro>> refill = sel =>
            {
                var want = new HashSet<Macro>(sel);
                lb.BeginUpdate();
                lb.Items.Clear();
                foreach (var m in store.Macros)
                    lb.Items.Add((playing && m == playingMacro ? "▶ " : "") + m.Name + (string.IsNullOrEmpty(m.Hotkey) ? "" : "   [" + m.Hotkey + "]"));
                for (int i = 0; i < store.Macros.Count; i++) if (want.Contains(store.Macros[i])) lb.SetSelected(i, true);
                lb.EndUpdate();
                bUndo.Enabled = deleted.Count > 0;
            };

            Action del = () =>
            {
                var sel = selected();
                if (sel.Count == 0) return;
                if (playing && sel.Contains(playingMacro))
                {
                    MessageBox.Show(f, "실행 중인 매크로('" + playingMacro.Name + "')는 지울 수 없어요. 먼저 멈추세요.", "삭제", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string q = sel.Count == 1 ? "'" + sel[0].Name + "' 매크로를 지울까요?" : sel.Count + "개 매크로를 지울까요?";
                if (MessageBox.Show(f, q + "\n(Ctrl+Z 로 되돌릴 수 있어요)", "삭제", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                var batch = new List<KeyValuePair<int, Macro>>();
                foreach (var m in sel) batch.Add(new KeyValuePair<int, Macro>(store.Macros.IndexOf(m), m));
                batch.Sort((a, b) => a.Key.CompareTo(b.Key));
                for (int i = batch.Count - 1; i >= 0; i--) store.Macros.RemoveAt(batch[i].Key);
                RememberDeleted(batch); removed += batch.Count; changed = true;
                int next = Math.Min(batch[0].Key, store.Macros.Count - 1);
                refill(next >= 0 ? new[] { store.Macros[next] } : new Macro[0]);
            };
            Action restore = () =>
            {
                if (deleted.Count == 0) return;
                var batch = deleted[deleted.Count - 1]; deleted.RemoveAt(deleted.Count - 1);
                foreach (var kv in batch)
                {
                    // 지운 사이에 같은 단축키를 다른 데 썼으면 단축키만 비움
                    if (!string.IsNullOrEmpty(kv.Value.Hotkey) && HotkeyOwner(kv.Value.Hotkey, kv.Value) != null) kv.Value.Hotkey = "";
                    store.Macros.Insert(Math.Min(kv.Key, store.Macros.Count), kv.Value);
                }
                removed = Math.Max(0, removed - batch.Count); changed = true;
                refill(batch.Select(kv => kv.Value));
            };
            Action<int> move = dir =>
            {
                var sel = selected();
                if (sel.Count == 0) return;
                var set = new HashSet<Macro>(sel);
                var L = store.Macros;
                if (dir < 0)
                {
                    for (int i = 1; i < L.Count; i++)
                        if (set.Contains(L[i]) && !set.Contains(L[i - 1])) { var t = L[i - 1]; L[i - 1] = L[i]; L[i] = t; }
                }
                else
                {
                    for (int i = L.Count - 2; i >= 0; i--)
                        if (set.Contains(L[i]) && !set.Contains(L[i + 1])) { var t = L[i + 1]; L[i + 1] = L[i]; L[i] = t; }
                }
                changed = true;
                refill(sel);
            };
            Action rename = () =>
            {
                var sel = selected();
                if (sel.Count != 1) return;
                string name = Prompt("이름 바꾸기", "새 이름", sel[0].Name);
                if (name == null) return;
                sel[0].Name = name; changed = true;
                refill(sel);
            };
            Action open = () =>
            {
                var sel = selected();
                if (sel.Count > 0) keep = sel[0];
                f.Close();
            };

            int bx = 368, bw = 136;
            var bUp = Btn("▲  위로", Chip, TextC, bw, 32, fUi); bUp.Location = new Point(S(bx), S(34)); bUp.Click += (s, e) => move(-1);
            var bDown = Btn("▼  아래로", Chip, TextC, bw, 32, fUi); bDown.Location = new Point(S(bx), S(72)); bDown.Click += (s, e) => move(1);
            var bName = Btn("이름 바꾸기  F2", Chip, TextC, bw, 32, fUi); bName.Location = new Point(S(bx), S(120)); bName.Click += (s, e) => rename();
            var bRemove = Btn("지우기  Delete", RedC, Color.White, bw, 32, fUi); bRemove.Location = new Point(S(bx), S(168)); bRemove.Click += (s, e) => del();
            bUndo = Btn("되돌리기  Ctrl+Z", Chip, TextC, bw, 32, fUi); bUndo.Location = new Point(S(bx), S(206)); bUndo.Click += (s, e) => restore();
            var bOpen = Btn("열기  Enter", Accent, Color.White, bw, 32, fUi); bOpen.Location = new Point(S(bx), S(346)); bOpen.Click += (s, e) => open();
            var bClose = Btn("닫기", Chip, TextC, bw, 32, fUi); bClose.Location = new Point(S(bx), S(392)); bClose.DialogResult = DialogResult.Cancel;
            f.Controls.AddRange(new Control[] { bUp, bDown, bName, bRemove, bUndo, bOpen, bClose });
            f.CancelButton = bClose;

            lb.KeyDown += (s, e) =>
            {
                bool handled = true;
                if (e.KeyCode == Keys.Delete) del();
                else if (e.KeyCode == Keys.Z && e.Control) restore();
                else if (e.KeyCode == Keys.A && e.Control) { lb.BeginUpdate(); for (int i = 0; i < lb.Items.Count; i++) lb.SetSelected(i, true); lb.EndUpdate(); }
                else if (e.KeyCode == Keys.F2) rename();
                else if (e.KeyCode == Keys.Enter) open();
                else if (e.Control && e.KeyCode == Keys.Up) move(-1);
                else if (e.Control && e.KeyCode == Keys.Down) move(1);
                else handled = false;
                if (handled) { e.Handled = true; e.SuppressKeyPress = true; }
            };
            lb.DoubleClick += (s, e) => open();

            refill(new[] { keep });
            f.Shown += (s, e) => lb.Focus();
            managing = true;
            try { f.ShowDialog(this); } finally { managing = false; }
            f.Dispose();

            if (store.Macros.Count == 0) { store.Macros.Add(DefaultMacro()); changed = true; }
            if (!changed && keep == Cur) return;
            ApplyHotkeys();
            int idx = store.Macros.IndexOf(keep);
            store.Selected = idx >= 0 ? idx : 0;
            RefreshMacroCombo(); LoadMacroToUi(); MarkDirty();
            if (removed > 0) Flash("✓ 매크로 " + removed + "개를 지웠어요 ('관리' 창에서 되돌릴 수 있어요)", OkText, 3000);
        }

        void SetMacroHotkey()
        {
            var target = Cur;
            CancelCapture();
            btnMacroHot.Text = "키를 누르세요…"; SetBtnColor(btnMacroHot, Accent);
            BeginCapture(true, "'" + target.Name + "' 전용 단축키를 누르세요 · Delete = 없애기 · Esc = 취소", (vk, c, sh, a) =>
            {
                if (vk < 0) { UpdateButtons(); return; }
                if (vk == 0x2E || vk == 0x08) { target.Hotkey = ""; ApplyHotkeys(); RefreshMacroCombo(); UpdateButtons(); MarkDirty(); Flash("단축키를 없앴어요", Muted, 2500); return; }
                string hk = Hotkey.Format(vk, c, sh, a);
                string clash = HotkeyOwner(hk, target);
                if (clash != null) { Flash(hk + " 는 이미 '" + clash + "' 에 쓰고 있어요", WarnText, 4000); UpdateButtons(); return; }
                target.Hotkey = hk; ApplyHotkeys(); RefreshMacroCombo(); UpdateButtons(); MarkDirty();
                Flash("✓ " + hk + " 를 누르면 '" + target.Name + "' 가 켜지고 꺼져요", OkText, 4000);
            });
        }

        /// 전역 단축키(시작/녹화/위치, 매크로별)와 편집기 단축키 중 이 키를 쓰는 것
        string HotkeyOwner(string hk, Macro except)
        {
            string g = GlobalHotkeyOwner(hk, except);
            if (g != null) return g;
            var a = EditorKeys.Owner(store.EditorKeys, hk, null);
            return a == null ? null : "편집기: " + a.Label;
        }

        string GlobalHotkeyOwner(string hk, Macro except)
        {
            if (string.Equals(hk, store.HotPlay, StringComparison.OrdinalIgnoreCase)) return "시작/정지";
            if (string.Equals(hk, store.HotRec, StringComparison.OrdinalIgnoreCase)) return "녹화";
            if (string.Equals(hk, store.HotPos, StringComparison.OrdinalIgnoreCase)) return "위치 찍기";
            foreach (var m in store.Macros)
                if (m != except && string.Equals(hk, m.Hotkey, StringComparison.OrdinalIgnoreCase)) return m.Name;
            return null;
        }

        string Prompt(string title, string label, string initial)
        {
            var f = DarkDialog(title, 340, 130);
            f.Controls.Add(Lbl(label, Muted, fSmall, 16, 12));
            TextBox tb; var box = TextBoxPanel(initial, 308, false, out tb); box.Location = new Point(S(16), S(36));
            var ok = Btn("확인", Accent, Color.White, 90, 32, fUi); ok.Location = new Point(S(234), S(84)); ok.DialogResult = DialogResult.OK;
            var cancel = Btn("취소", Chip, TextC, 90, 32, fUi); cancel.Location = new Point(S(138), S(84)); cancel.DialogResult = DialogResult.Cancel;
            f.Controls.AddRange(new Control[] { box, ok, cancel });
            f.AcceptButton = ok; f.CancelButton = cancel;
            f.Shown += (s, e) => { tb.Focus(); tb.SelectAll(); };
            string result = f.ShowDialog(this) == DialogResult.OK ? tb.Text.Trim() : null;
            f.Dispose();
            return string.IsNullOrEmpty(result) ? null : result;
        }

    }
}
