using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KeyFlow
{
    /// 매크로 여러 개 고르기 창 (삭제 버튼 아래에 붙어서 열림). 키 처리는 MainForm 이 맡음.
    class MacroPickForm : Form
    {
        public Func<Keys, bool> CmdKey;
        protected override bool ShowWithoutActivation { get { return false; } }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (CmdKey != null && CmdKey(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    partial class MainForm
    {
        // ─────────────────────── 여러 개 지우기 / 되돌리기 ───────────────────────
        class DeletedBatch
        {
            public List<KeyValuePair<int, Macro>> Items = new List<KeyValuePair<int, Macro>>();   // 원래 위치, 매크로 (위치 오름차순)
            public Macro AutoDefault;   // 다 지워져서 대신 넣은 예제 매크로
        }

        readonly List<DeletedBatch> deleteUndo = new List<DeletedBatch>();
        const int DeleteUndoMax = 20;

        MacroPickForm pickForm; ListBox pickList; Button pickDel;
        DateTime pickClosedAt = DateTime.MinValue;

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        const int LB_GETCARETINDEX = 0x019F;

        /// 지정한 위치의 매크로들을 확인 없이 지움 (Ctrl+Z 로 되돌리기). 실행 중인 매크로는 건너뜀.
        void DeleteMacros(IEnumerable<int> indices)
        {
            var idx = indices.Where(i => i >= 0 && i < store.Macros.Count).Distinct().OrderBy(i => i).ToList();
            if (idx.Count == 0) return;
            int skipped = 0;
            if (playing && playingMacro != null)
            {
                int before = idx.Count;
                idx.RemoveAll(i => store.Macros[i] == playingMacro);
                skipped = before - idx.Count;
            }
            if (idx.Count == 0) { Flash("실행 중인 매크로는 지울 수 없어요", WarnText, 3000); return; }

            SaveEditorToCur();
            var batch = new DeletedBatch();
            foreach (int i in idx) batch.Items.Add(new KeyValuePair<int, Macro>(i, store.Macros[i]));
            for (int k = idx.Count - 1; k >= 0; k--) store.Macros.RemoveAt(idx[k]);
            if (store.Macros.Count == 0) { batch.AutoDefault = DefaultMacro(); store.Macros.Add(batch.AutoDefault); }

            deleteUndo.Add(batch);
            if (deleteUndo.Count > DeleteUndoMax) deleteUndo.RemoveAt(0);

            // 지운 자리 바로 다음 것 (끝이었으면 마지막 것)
            store.Selected = Math.Max(0, Math.Min(idx[0], store.Macros.Count - 1));
            ApplyHotkeys();
            RefreshMacroCombo(); LoadMacroToUi(); MarkDirty();
            RefreshPickList(new[] { store.Selected });
            Flash(idx.Count + "개 삭제됨 · Ctrl+Z 되돌리기" + (skipped > 0 ? " · 실행 중인 매크로는 남겨 뒀어요" : ""), OkText, 6000);
        }

        void UndoDeleteMacros()
        {
            if (deleteUndo.Count == 0) { Flash("되돌릴 삭제가 없어요", Muted, 2500); return; }
            var batch = deleteUndo[deleteUndo.Count - 1];
            deleteUndo.RemoveAt(deleteUndo.Count - 1);
            SaveEditorToCur();
            // 다 지워서 대신 들어간 예제가 손대지 않은 채로 남아 있으면 치움
            if (batch.AutoDefault != null && store.Macros.Count == 1 && store.Macros[0] == batch.AutoDefault &&
                batch.AutoDefault.Script == DefaultMacro().Script)
                store.Macros.Clear();
            var restored = new List<int>();
            foreach (var kv in batch.Items)
            {
                int at = Math.Min(kv.Key, store.Macros.Count);
                store.Macros.Insert(at, kv.Value);
                restored.Add(at);
            }
            store.Selected = restored[0];
            ApplyHotkeys();
            RefreshMacroCombo(); LoadMacroToUi(); MarkDirty();
            RefreshPickList(restored);
            Flash(restored.Count + "개 되돌렸어요", OkText, 3000);
        }

        /// 목록(매크로 콤보/고르기 창)에 포커스가 있을 때의 키. 처리했으면 true.
        bool MacroListKey(Keys k, bool inPicker)
        {
            if (k == Keys.Delete)
            {
                if (inPicker) DeleteMacros(PickSelection());
                else DeleteMacros(new[] { store.Selected });
                return true;
            }
            if (k == (Keys.Control | Keys.Z)) { UndoDeleteMacros(); return true; }
            if (k == (Keys.Control | Keys.A))
            {
                if (inPicker) PickSelectAll(); else ShowMacroPicker(true);
                return true;
            }
            if (inPicker && (k == Keys.Escape || k == Keys.Enter)) { ClosePicker(); return true; }
            return false;
        }

        ContextMenuStrip MacroListMenu(bool inPicker)
        {
            var m = new ContextMenuStrip();
            m.Items.Add("삭제 (Del)", null, (s, e) => MacroListKey(Keys.Delete, inPicker));
            m.Items.Add("모두 선택 (Ctrl+A)", null, (s, e) => MacroListKey(Keys.Control | Keys.A, inPicker));
            return m;
        }

        List<int> PickSelection()
        {
            if (pickList == null) return new List<int>();
            return pickList.SelectedIndices.Cast<int>().ToList();
        }

        void PickSelectAll()
        {
            if (pickList == null) return;
            loading = true;   // 전부 고르는 동안 편집기 내용이 바뀌지 않게
            pickList.BeginUpdate();
            for (int i = 0; i < pickList.Items.Count; i++) pickList.SetSelected(i, true);
            pickList.EndUpdate();
            loading = false;
            UpdatePickButton();
        }

        void UpdatePickButton()
        {
            if (pickDel == null) return;
            int n = pickList.SelectedIndices.Count;
            pickDel.Text = n > 1 ? "선택한 " + n + "개 삭제" : "삭제";
            pickDel.Enabled = n > 0;
        }

        string MacroLabel(Macro m)
        {
            return m.Name + (string.IsNullOrEmpty(m.Hotkey) ? "" : "   [" + m.Hotkey + "]");
        }

        void RefreshPickList(IEnumerable<int> select)
        {
            if (pickList == null || pickForm == null || pickForm.IsDisposed) return;
            loading = true;
            pickList.BeginUpdate();
            pickList.Items.Clear();
            foreach (var m in store.Macros) pickList.Items.Add(MacroLabel(m));
            foreach (int i in select) if (i >= 0 && i < pickList.Items.Count) pickList.SetSelected(i, true);
            if (store.Selected < pickList.Items.Count) pickList.TopIndex = Math.Max(0, Math.Min(pickList.TopIndex, store.Selected));
            pickList.EndUpdate();
            loading = false;
            SizePicker();
            UpdatePickButton();
        }

        void SizePicker()
        {
            int rows = Math.Max(1, Math.Min(store.Macros.Count, 14));
            pickList.Height = rows * pickList.ItemHeight;
            pickForm.ClientSize = new Size(pickForm.ClientSize.Width, S(6) + pickList.Height + S(6) + S(30) + S(8));
            pickDel.Top = pickList.Bottom + S(6);
        }

        void ClosePicker()
        {
            if (pickForm != null && !pickForm.IsDisposed) pickForm.Close();
            cbMacros.Focus();   // 키보드로 닫았으면 Del / Ctrl+Z 를 바로 이어서 쓸 수 있게
        }

        /// 삭제 버튼: 매크로 목록을 펼쳐서 여러 개 고르고 지울 수 있게 함
        void ShowMacroPicker(bool selectAll)
        {
            if (pickForm != null && !pickForm.IsDisposed) { if (selectAll) PickSelectAll(); pickForm.Activate(); return; }
            if (!selectAll && (DateTime.UtcNow - pickClosedAt).TotalMilliseconds < 400) return;   // 열려 있을 때 버튼을 다시 누름 = 닫기

            var f = new MacroPickForm();
            f.FormBorderStyle = FormBorderStyle.None; f.ShowInTaskbar = false; f.StartPosition = FormStartPosition.Manual;
            f.AutoScaleMode = AutoScaleMode.None; f.BackColor = Panel1; f.ForeColor = TextC; f.Font = fUi; f.TopMost = TopMost;
            f.Text = "매크로 삭제";
            f.ClientSize = new Size(S(442), S(200));

            var lb = new ListBox();
            lb.SelectionMode = SelectionMode.MultiExtended; lb.DrawMode = DrawMode.OwnerDrawFixed; lb.IntegralHeight = false;
            lb.BorderStyle = BorderStyle.None; lb.BackColor = InputC; lb.ForeColor = TextC; lb.Font = fUi;
            lb.ItemHeight = S(26);
            lb.Location = new Point(S(6), S(6)); lb.Width = f.ClientSize.Width - S(12);
            lb.DrawItem += (s, e) =>
            {
                if (e.Index < 0 || e.Index >= store.Macros.Count) return;
                bool sel = (e.State & DrawItemState.Selected) != 0;
                using (var bg = new SolidBrush(sel ? Accent : InputC)) e.Graphics.FillRectangle(bg, e.Bounds);
                var m = store.Macros[e.Index];
                string text = (playing && playingMacro == m ? "▶ " : "") + MacroLabel(m);
                var font = e.Index == store.Selected ? fBold : fUi;
                var r = new Rectangle(e.Bounds.X + S(8), e.Bounds.Y, e.Bounds.Width - S(10), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, text, font, r, sel ? Color.White : TextC,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            lb.SelectedIndexChanged += (s, e) =>
            {
                if (loading) return;
                UpdatePickButton();
                // 편집기에는 마지막으로 누른(커서가 있는) 매크로를 보여 줌
                int caret = (int)SendMessage(lb.Handle, LB_GETCARETINDEX, IntPtr.Zero, IntPtr.Zero);
                if (caret >= 0 && caret < store.Macros.Count && lb.GetSelected(caret) && caret != store.Selected)
                {
                    SelectMacro(store.Macros[caret]);
                    lb.Invalidate();
                }
            };
            lb.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Right) return;
                int i = lb.IndexFromPoint(e.Location);
                if (i >= 0 && !lb.GetSelected(i)) { lb.ClearSelected(); lb.SetSelected(i, true); }
            };
            lb.ContextMenuStrip = MacroListMenu(true);

            var del = Btn("삭제", Chip, TextC, 140, 30, fUi);
            del.Left = f.ClientSize.Width - S(6) - del.Width;
            del.Click += (s, e) => { DeleteMacros(PickSelection()); if (pickList != null) pickList.Focus(); };

            f.Controls.Add(lb); f.Controls.Add(del);
            f.CmdKey = k => MacroListKey(k, true);
            f.Deactivate += (s, e) => { if (!f.IsDisposed) f.BeginInvoke(new Action(() => { if (!f.IsDisposed && !f.ContainsFocus && Form.ActiveForm != f) { pickClosedAt = DateTime.UtcNow; f.Close(); } })); };
            f.FormClosed += (s, e) =>
            {
                pickForm = null; pickList = null; pickDel = null;
            };

            pickForm = f; pickList = lb; pickDel = del;
            RefreshPickList(new[] { store.Selected });
            if (selectAll) PickSelectAll();

            var at = cbMacros.Parent.PointToScreen(new Point(cbMacros.Left, cbMacros.Bottom + S(4)));
            var wa = Screen.FromControl(this).WorkingArea;
            at.X = Math.Max(wa.Left, Math.Min(at.X, wa.Right - f.Width));
            at.Y = Math.Max(wa.Top, Math.Min(at.Y, wa.Bottom - f.Height));
            f.Location = at;
            f.Show(this);
            lb.Focus();
        }
    }
}
