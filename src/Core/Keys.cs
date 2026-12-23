using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace KeyFlow
{
    // ───────────────────────── 키 이름 ─────────────────────────
    static class KeyNames
    {
        static readonly Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<int, string> rev = new Dictionary<int, string>();

        static KeyNames()
        {
            for (char c = 'A'; c <= 'Z'; c++) Add(c, c.ToString());
            for (char c = '0'; c <= '9'; c++) Add(c, c.ToString());
            for (int i = 1; i <= 24; i++) Add(0x6F + i, "F" + i);
            for (int i = 0; i <= 9; i++) Add(0x60 + i, "Num" + i, "Numpad" + i);
            Add(0x20, "Space", "스페이스", "스페이스바");
            Add(0x0D, "Enter", "Return", "엔터");
            Add(0x09, "Tab", "탭키");
            Add(0x10, "Shift", "시프트");
            Add(0x11, "Ctrl", "Control", "컨트롤");
            Add(0x12, "Alt");
            Add(0xA1, "RShift"); Add(0xA3, "RCtrl"); Add(0xA5, "RAlt");
            Add(0x1B, "Esc", "Escape");
            Add(0x08, "Backspace", "BS");
            Add(0x2E, "Delete", "Del"); Add(0x2D, "Insert", "Ins");
            Add(0x24, "Home"); Add(0x23, "End"); Add(0x21, "PgUp", "PageUp"); Add(0x22, "PgDn", "PageDown");
            Add(0x25, "Left", "←"); Add(0x26, "Up", "↑"); Add(0x27, "Right", "→"); Add(0x28, "Down", "↓");
            Add(0x14, "CapsLock", "Caps");
            Add(0xC0, "`", "~"); Add(0xBD, "-"); Add(0xBB, "="); Add(0xDB, "["); Add(0xDD, "]");
            Add(0xBA, ";"); Add(0xDE, "'"); Add(0xBC, ","); Add(0xBE, "."); Add(0xBF, "/"); Add(0xDC, "\\");
            Add(0x15, "한영", "HanEng"); Add(0x19, "한자", "Hanja");
            Add(0x5B, "Win", "LWin"); Add(0x5D, "Menu", "Apps");
            Add(0x6A, "Num*"); Add(0x6B, "Num+"); Add(0x6D, "Num-"); Add(0x6E, "Num."); Add(0x6F, "Num/");
            Add(0x2C, "PrintScreen"); Add(0x91, "ScrollLock"); Add(0x13, "Pause");
            rev[0xA0] = "Shift"; rev[0xA2] = "Ctrl"; rev[0xA4] = "Alt";
            map["LShift"] = 0xA0; map["LCtrl"] = 0xA2; map["LAlt"] = 0xA4;
        }

        static void Add(int vk, params string[] names)
        {
            foreach (var n in names) map[n] = vk;
            if (!rev.ContainsKey(vk)) rev[vk] = names[0];
        }

        public static bool TryParse(string s, out int vk)
        {
            s = s.Trim();
            if (map.TryGetValue(s, out vk)) return true;
            if (s.Length > 2 && s.StartsWith("VK", StringComparison.OrdinalIgnoreCase))
            {
                try { vk = Convert.ToInt32(s.Substring(2), 16); return vk > 0 && vk < 256; } catch { }
            }
            vk = 0; return false;
        }

        /// "Ctrl+C" 를 "Ctrl", "C" 로 나눔. "Num+" 키는 '+' 가 이름에 들어 있어서 한 덩어리로 둠 (예: Ctrl+Num+)
        public static List<string> SplitCombo(string s)
        {
            var parts = new List<string>();
            foreach (var p in s.Split('+'))
            {
                if (p.Trim().Length == 0 && parts.Count > 0 && parts[parts.Count - 1].Trim().Equals("Num", StringComparison.OrdinalIgnoreCase))
                {
                    parts[parts.Count - 1] += "+";
                    continue;
                }
                parts.Add(p);
            }
            return parts;
        }

        /// "E" 또는 "Ctrl+C" 같은 조합
        public static int[] ParseCombo(string s)
        {
            int vk;
            if (TryParse(s, out vk)) return new[] { vk };
            var parts = SplitCombo(s);
            if (parts.Count < 2) return null;
            var list = new List<int>();
            foreach (var p in parts)
            {
                if (!TryParse(p, out vk)) return null;
                list.Add(vk);
            }
            return list.ToArray();
        }

        public static string Name(int vk)
        {
            string n;
            if (rev.TryGetValue(vk, out n)) return n;
            return "VK" + vk.ToString("X2");
        }

        public static bool IsModifier(int vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 || (vk >= 0xA0 && vk <= 0xA5) || vk == 0x5B || vk == 0x5C;
        }

        public static bool IsExtended(int vk)
        {
            switch (vk)
            {
                case 0x21: case 0x22: case 0x23: case 0x24: case 0x25: case 0x26: case 0x27: case 0x28:
                case 0x2D: case 0x2E: case 0x5B: case 0x5C: case 0x5D: case 0xA3: case 0xA5: case 0x6F: case 0x90:
                    return true;
            }
            return false;
        }
    }

    // ───────────────────────── 단축키 ─────────────────────────
    class Hotkey
    {
        public int Vk; public bool Ctrl, Shift, Alt;

        public static Hotkey Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var h = new Hotkey();
            foreach (var part in KeyNames.SplitCombo(s))
            {
                var p = part.Trim();
                if (p.Length == 0) continue;
                if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) h.Ctrl = true;
                else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) h.Shift = true;
                else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) h.Alt = true;
                else { int vk; if (KeyNames.TryParse(p, out vk)) h.Vk = vk; }
            }
            return h.Vk == 0 ? null : h;
        }

        public static string Format(int vk, bool c, bool s, bool a)
        {
            var sb = new StringBuilder();
            if (c) sb.Append("Ctrl+");
            if (s) sb.Append("Shift+");
            if (a) sb.Append("Alt+");
            sb.Append(KeyNames.Name(vk));
            return sb.ToString();
        }

        public bool Matches(int vk, bool c, bool s, bool a)
        {
            return vk == Vk && c == Ctrl && s == Shift && a == Alt;
        }

        /// 멈출 때 쓰는 느슨한 비교: 다른 Ctrl / Shift / Alt 를 같이 누르고 있어도 됨
        /// (게임에서 Shift 로 달리는 중에 F6 을 눌러도 멈추게)
        public bool MatchesWithExtra(int vk, bool c, bool s, bool a)
        {
            return vk == Vk && (c || !Ctrl) && (s || !Shift) && (a || !Alt);
        }
    }

}
