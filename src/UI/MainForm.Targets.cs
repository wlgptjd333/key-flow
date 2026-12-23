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
        // ─────────────────────── 입력 보낼 곳 ───────────────────────

        string TargetDisplayName()
        {
            return string.IsNullOrEmpty(store.TargetTitle) ? store.Target : store.TargetTitle;
        }

        /// 상태 표시줄용 한 줄 요약
        string TargetSummary()
        {
            if (store.Target == "") return "전체 (지금 켜진 창)";
            return "'" + TargetDisplayName() + "' " + (store.TargetBackground ? "(백그라운드)" : "에서만 (다른 창이면 일시정지)");
        }

        /// 보낼 곳을 바꿨을 때 어떻게 동작하는지 알려 줌
        void FlashTargetHint()
        {
            if (store.Target == "")
                Flash("전체: 지금 켜진 창이 어디든 입력해요. (KeyFlow 창에는 입력하지 않아요)", Muted, 5000);
            else if (store.TargetBackground)
                Flash("백그라운드: 화면·마우스를 건드리지 않고 '" + TargetDisplayName() + "' 에만 보내요. 메모장 같은 일반 프로그램용이에요 — 게임은 반응하지 않아요.", WarnText, 9000);
            else
                Flash("'" + TargetDisplayName() + "' 창이 활성일 때만 입력해요. 다른 창으로 가면 자동으로 멈췄다가, 돌아오면 이어서 해요.", OkText, 7000);
        }

        class WinInfo { public IntPtr H; public string Proc; public string Title; }

        static List<WinInfo> ListWindows()
        {
            var list = new List<WinInfo>();
            int self = Process.GetCurrentProcess().Id;
            var names = new Dictionary<uint, string>();
            Native.EnumWindows((h, l) =>
            {
                if (!Native.IsWindowVisible(h)) return true;
                if (Native.GetWindow(h, 4) != IntPtr.Zero) return true;              // 소유자가 있는 창(대화상자 등) 제외
                if ((Native.GetWindowLong(h, -20) & 0x80) != 0) return true;         // 툴 윈도우 제외
                if (Native.IsCloaked(h)) return true;
                string title = Native.WindowTitle(h);
                if (string.IsNullOrWhiteSpace(title)) return true;
                uint pid; Native.GetWindowThreadProcessId(h, out pid);
                if (pid == self) return true;
                string proc;
                if (!names.TryGetValue(pid, out proc))
                {
                    try { using (var p = Process.GetProcessById((int)pid)) proc = p.ProcessName; } catch { proc = "?"; }
                    names[pid] = proc;
                }
                list.Add(new WinInfo { H = h, Proc = proc, Title = title });
                return true;
            }, IntPtr.Zero);
            return list;
        }

        void RefreshTargets()
        {
            loading = true;
            var items = new List<TargetItem>();
            items.Add(new TargetItem { Proc = "" });
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var found = new List<TargetItem>();
            foreach (var w in ListWindows())
            {
                string key = w.Proc == "ApplicationFrameHost" ? w.Proc + "|" + w.Title : w.Proc;
                if (!seen.Add(key)) continue;
                found.Add(new TargetItem { Proc = w.Proc, Title = w.Title });
            }
            found = found.OrderBy(t => t.Title).ToList();
            items.AddRange(found);
            int idx = FindTargetIndex(items);
            if (store.Target != "" && idx < 0)
            {
                items.Insert(1, new TargetItem { Proc = store.Target, Title = store.TargetTitle, Missing = true });
                idx = 1;
            }
            cbTarget.Items.Clear();
            foreach (var it in items) cbTarget.Items.Add(it);
            cbTarget.SelectedIndex = idx < 0 ? 0 : idx;
            loading = false;
        }

        int FindTargetIndex(List<TargetItem> items)
        {
            if (store.Target == "") return 0;
            for (int i = 1; i < items.Count; i++)
            {
                var t = items[i];
                if (!t.Proc.Equals(store.Target, StringComparison.OrdinalIgnoreCase)) continue;
                if (t.Proc == "ApplicationFrameHost" && !string.Equals(Trunc(store.TargetTitle ?? "", 40), Trunc(t.Title ?? "", 40))) continue;
                return i;
            }
            return -1;
        }

        /// 화면의 이 자리에 있는 프로그램 창. 나중에 이름으로 다시 찾을 수 있는 창만 (작업 표시줄 · 대화상자 등은 false)
        static bool FrameAt(int x, int y, out string proc, out Rectangle bounds)
        {
            proc = null; bounds = Rectangle.Empty;
            IntPtr h = Native.GetAncestor(Native.WindowFromPoint(new Native.POINT { X = x, Y = y }), 2);
            if (h == IntPtr.Zero || Native.IsShellWindow(h)) return false;
            uint pid = Native.ProcessOf(h);
            if (pid == SelfPid) return false;
            proc = Native.ProcessName(pid);
            if (string.IsNullOrEmpty(proc) || proc == "ApplicationFrameHost" || proc.IndexOf('#') >= 0 || FindTargetWindow(proc, null) != h) return false;
            bounds = Native.ClientBounds(h);
            return bounds.Contains(x, y);
        }

        static string Trunc(string s, int n) { return s.Length <= n ? s : s.Substring(0, n) + "…"; }

        static IntPtr FindTargetWindow(string proc, string title)
        {
            if (string.IsNullOrEmpty(proc)) return IntPtr.Zero;
            IntPtr best = IntPtr.Zero;
            foreach (var w in ListWindows())
            {
                if (!w.Proc.Equals(proc, StringComparison.OrdinalIgnoreCase)) continue;
                if (proc == "ApplicationFrameHost")
                {
                    if (string.Equals(Trunc(w.Title, 40), Trunc(title ?? "", 40))) return w.H;
                    continue;
                }
                if (best == IntPtr.Zero) best = w.H;
                if (title != null && w.Title == title) return w.H;
            }
            if (best != IntPtr.Zero) return best;
            // 최소화된 창 등은 목록에 없을 수 있으니 프로세스로도 찾기
            foreach (var p in Process.GetProcessesByName(proc))
            {
                try { if (p.MainWindowHandle != IntPtr.Zero) return p.MainWindowHandle; }
                catch { }
                finally { p.Dispose(); }
            }
            return IntPtr.Zero;
        }

    }
}
