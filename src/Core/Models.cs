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
    // ───────────────────────── 저장 데이터 ─────────────────────────
    public class Macro
    {
        public string Name;
        public string Script;
        public bool Infinite;
        public int Count;
        public string Hotkey;      // 이 매크로 전용 시작/정지 단축키 ("" = 없음)
        public Macro() { Name = "새 매크로"; Script = ""; Infinite = true; Count = 1; Hotkey = ""; }
    }

    public class Store
    {
        public List<Macro> Macros;
        public int Selected;
        public string HotPlay, HotRec, HotPos;
        public bool TopMost;
        public bool RecMouse;
        public string Target;       // "" = 지금 켜진 창, 그 외 = 대상 프로세스 이름
        public string TargetTitle;
        public int DefaultHold;
        public int ImageTol;
        public bool TargetBackground;   // 프로그램을 골랐을 때: false = 그 창이 활성일 때만 실제 입력, true = 백그라운드(메시지)
        public bool ShowToast;          // 다른 창을 쓰는 동안 시작 · 정지 · 오류를 화면 위에 잠깐 표시
        public Dictionary<string, string> EditorKeys;   // 편집기 단축키 중 사용자가 바꾼 것만 (동작 id → 키, "" = 없음). 나머지는 기본값
        public Store()
        {
            Macros = new List<Macro>(); Selected = 0;
            HotPlay = "F6"; HotRec = "F8"; HotPos = "F9";
            TopMost = false; RecMouse = false; Target = ""; TargetTitle = "";
            DefaultHold = 50; ImageTol = 30; TargetBackground = false; ShowToast = true;
            EditorKeys = new Dictionary<string, string>();
        }
    }

}
