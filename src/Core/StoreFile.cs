using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace KeyFlow
{
    // ───────────────────────── 저장 파일 읽기/쓰기 ─────────────────────────
    /// KeyFlow.json 을 안전하게 다룸.
    /// · 쓰기: 임시 파일에 다 쓴 다음 한 번에 바꿔치기 → 저장 도중 꺼져도 기존 파일이 깨지지 않음
    /// · 읽기: 파일이 깨져 있으면 null + 이유를 돌려줌 (빈 설정으로 덮어쓰기 전에 백업할 수 있게)
    static class StoreFile
    {
        /// 파일을 읽어 Store 로. 깨졌거나 비어 있으면 null 과 이유(error). 파일이 없으면 null, error = null.
        public static Store Read(string path, out string error)
        {
            error = null;
            if (!File.Exists(path)) return null;
            string text;
            try { text = File.ReadAllText(path, Encoding.UTF8); }
            catch (Exception ex) { error = ex.Message; return null; }
            if (text.Trim().Length == 0) { error = "파일이 비어 있어요"; return null; }
            try
            {
                var s = new JavaScriptSerializer().Deserialize<Store>(text);
                if (s == null) { error = "내용을 읽을 수 없어요"; return null; }
                return s;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        public static string Serialize(Store s) { return new JavaScriptSerializer().Serialize(s); }

        /// 임시 파일(path.tmp)에 먼저 쓰고 원본과 바꿔치기. 실패하면 예외.
        public static void Write(string path, string json)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            try
            {
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, null, true); return; }
                    catch (IOException) { }
                    catch (PlatformNotSupportedException) { }
                    // 일부 파일 시스템(네트워크 드라이브 등)은 Replace 를 지원하지 않음 → 덮어쓰기
                    File.Copy(tmp, path, true);
                    File.Delete(tmp);
                }
                else File.Move(tmp, path);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        /// 깨진 파일을 옆에 "KeyFlow.json.broken-날짜" 로 복사해 둠. 복사한 파일 경로 (실패하면 null).
        public static string Backup(string path)
        {
            try
            {
                string bak = path + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(path, bak, true);
                return bak;
            }
            catch { return null; }
        }
    }
}
