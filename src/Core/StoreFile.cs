using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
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
            bool busy;
            return Read(path, out error, out busy);
        }

        /// busy = 내용이 깨진 게 아니라 열 수가 없음 (백신 · 동기화 프로그램이 잡고 있음 등). 새 파일로 덮어쓰면 안 됨.
        public static Store Read(string path, out string error, out bool busy)
        {
            error = null; busy = false;
            if (!File.Exists(path)) return null;
            string text = null;
            for (int i = 0; ; i++)
            {
                try { text = File.ReadAllText(path, Encoding.UTF8); break; }
                catch (Exception ex)
                {
                    if (i >= 10) { error = ex.Message; busy = true; return null; }
                    Thread.Sleep(100);   // 잠깐 잡고 있는 경우가 많아서 조금 기다렸다가 다시
                }
            }
            if (text.Trim().Length == 0) { error = "파일이 비어 있어요"; return null; }
            try
            {
                var s = Json().Deserialize<Store>(text);
                if (s == null) { error = "내용을 읽을 수 없어요"; return null; }
                return s;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        /// 기본 한도(약 200만 글자)를 넘는 긴 녹화도 저장하고 읽을 수 있게
        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }

        public static string Serialize(Store s) { return Json().Serialize(s); }

        /// 가장 최근에 저장된 파일부터 (없는 파일은 뒤로, 같으면 원래 순서).
        /// 실행 파일 폴더에 쓸 수 없어서 AppData 에 저장한 적이 있으면 그쪽이 최신임
        public static List<string> NewestFirst(params string[] paths)
        {
            return paths.OrderByDescending(p => File.Exists(p) ? File.GetLastWriteTimeUtc(p) : DateTime.MinValue).ToList();
        }

        /// 이 폴더에 새 파일을 만들 수 있는지 (저장 실패가 폴더 권한 때문인지, 잠깐 막힌 건지 구분)
        public static bool CanWriteFolder(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, "KeyFlow.write-test-" + Guid.NewGuid().ToString("N"));
                using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
                return true;
            }
            catch { return false; }
        }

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
