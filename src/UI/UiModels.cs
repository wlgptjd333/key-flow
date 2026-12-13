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
    class RecItem
    {
        public bool Mouse; public string Kind; public int Vk; public string Btn; public int X, Y; public int Hold; public int Delay;
        public int Clicks;   // 스크롤: 양수 = 위, 음수 = 아래
    }

    class TargetItem
    {
        public string Proc; public string Title; public bool Missing;
        public override string ToString()
        {
            if (string.IsNullOrEmpty(Proc)) return "전체 · 지금 켜진 창 어디든";
            string shown = string.IsNullOrEmpty(Title) ? "" : (Title.Length <= 40 ? Title : Title.Substring(0, 40) + "…");
            if (Missing) return (string.IsNullOrEmpty(shown) ? Proc : shown) + "  (지금 꺼져 있음)";
            return shown + "  [" + Proc + "]";
        }
    }

}
