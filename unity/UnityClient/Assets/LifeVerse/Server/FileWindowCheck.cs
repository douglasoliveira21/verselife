using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LifeVerse.Unity.UI;
using LifeVerse.Unity.World;
using UnityEngine;

namespace LifeVerse.Unity.Server
{
    /// <summary>
    /// Opens the real "Abrir" window of Windows from the running game and answers it, the way a person does:
    ///   LifeVerse.exe -screen-fullscreen 0 -lifeverse-file-window-check
    /// It checks that the window belongs to the game's window, that the game goes on drawing behind it, that the file chosen arrives, that giving up does nothing and that an exclusive
    /// full screen is left while the window is open. It shows windows on the screen, so it only runs when asked. Ends with "event=file_window_check result=passed|failed".
    /// </summary>
    public sealed class FileWindowCheck : MonoBehaviour
    {
        private const string Flag = "-lifeverse-file-window-check";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() { if (Array.IndexOf(Environment.GetCommandLineArgs(), Flag) >= 0) new GameObject("File Window Check").AddComponent<FileWindowCheck>(); }

        private int _failed;
        private void Record(string name, bool ok, string detail = "") { if (!ok) _failed++; Console.WriteLine($"event=file_window_step name={name} result={(ok ? "ok" : "FAIL")} detail={detail}"); }
        private static IEnumerator Until(Func<bool> condition, float seconds) { var end = Time.realtimeSinceStartup + seconds; while (!condition() && Time.realtimeSinceStartup < end) yield return null; }

        private IEnumerator Start()
        {
            Application.runInBackground = true; Application.targetFrameRate = 60;
            var folder = Path.Combine(Path.GetTempPath(), "lv-janela-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "modelo de teste ç.glb"); File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
            var ui = UiRoot.Create(new UserSettings { AutoScale = false }); yield return new WaitForSeconds(1.5f);
            var got = ""; var told = ""; FileChooser.Tell = words => told = words;
            void Ask(string title) => FileChooser.Open(ui, title, new[] { ".glb" }, path => got = path, folder);
            Record("system_window", FileChooser.UseSystem());

            foreach (var exclusive in new[] { false, true })
            {
                var name = exclusive ? "exclusive" : "window";
                if (exclusive)
                {
                    Screen.fullScreenMode = FullScreenMode.ExclusiveFullScreen; yield return new WaitForSeconds(2f);
                    if (Screen.fullScreenMode != FullScreenMode.ExclusiveFullScreen) { Console.WriteLine("event=file_window_note exclusive full screen not available here: " + Screen.fullScreenMode); break; }
                }
                var before = Screen.fullScreenMode; got = ""; var title = "LifeVerse " + name + " " + Guid.NewGuid().ToString("N");
                Ask(title); var seen = Task.Run(() => Native.Wait(title)); yield return Until(() => seen.IsCompleted, 25f); yield return new WaitForSeconds(1f);
                var dialog = seen.IsCompleted ? seen.Result : IntPtr.Zero; var owner = dialog == IntPtr.Zero ? "" : Native.Class(Native.GetWindow(dialog, 4));   // 4: the owner
                Record(name + "_opens_over_the_game", dialog != IntPtr.Zero && owner == "UnityWndClass", "owner " + owner);
                if (exclusive) Record("exclusive_left_while_open", Screen.fullScreenMode == FullScreenMode.FullScreenWindow, Screen.fullScreenMode.ToString());
                var frame = Time.frameCount; yield return new WaitForSeconds(1f);
                Record(name + "_game_keeps_drawing", FileChooser.Waiting && Time.frameCount > frame + 10, (Time.frameCount - frame) + " frames in 1 s");
                var typed = Task.Run(() => Native.Choose(dialog, file)); yield return Until(() => got.Length > 0, 15f);
                Record(name + "_file_arrives", got == file && told.Length == 0, got.Length > 0 ? Path.GetFileName(got) : "nothing " + told);
                if (!typed.IsCompleted || FileChooser.Waiting) { Native.Close(dialog); yield return Until(() => !FileChooser.Waiting, 5f); }
                yield return new WaitForSeconds(1f);
                if (exclusive) Record("exclusive_back", Screen.fullScreenMode == before, Screen.fullScreenMode.ToString());

                got = ""; title = "LifeVerse desistir " + name + " " + Guid.NewGuid().ToString("N");
                Ask(title); var again = Task.Run(() => Native.Wait(title)); yield return Until(() => again.IsCompleted, 25f); yield return new WaitForSeconds(1f);
                if (again.IsCompleted) Native.Close(again.Result); yield return Until(() => !FileChooser.Waiting, 10f); yield return new WaitForSeconds(1f);
                Record(name + "_giving_up_does_nothing", again.IsCompleted && again.Result != IntPtr.Zero && !FileChooser.Waiting && got.Length == 0 && told.Length == 0);
            }
            Screen.fullScreenMode = FullScreenMode.Windowed; yield return new WaitForSeconds(.5f);
            try { Directory.Delete(folder, true); } catch (IOException) { }
            Console.WriteLine($"event=file_window_check result={(_failed == 0 ? "passed" : "failed")} failed={_failed}");
            CheckRun.Quit(_failed == 0 ? 0 : 1);
        }

        /// <summary>Plays the person in front of the window. Called outside the game's thread.</summary>
        private static class Native
        {
            private delegate bool EachWindow(IntPtr window, IntPtr state);
            [DllImport("user32.dll")] private static extern bool EnumWindows(EachWindow each, IntPtr state);
            [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EachWindow each, IntPtr state);
            [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr window, StringBuilder text, int most);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr window, StringBuilder text, int most);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageW(IntPtr window, uint message, IntPtr first, string text);
            [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr first, IntPtr second);
            [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
            [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr window);
            [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr window, uint which);

            public static string Class(IntPtr window) { var text = new StringBuilder(100); GetClassNameW(window, text, text.Capacity); return text.ToString(); }

            public static IntPtr Wait(string title)
            {
                var own = (uint)Process.GetCurrentProcess().Id; var found = IntPtr.Zero; var clock = Stopwatch.StartNew();
                while (found == IntPtr.Zero && clock.Elapsed.TotalSeconds < 20)
                {
                    Thread.Sleep(100);
                    EnumWindows((window, _) =>
                    {
                        GetWindowThreadProcessId(window, out var process); if (process != own || !IsWindowVisible(window)) return true;
                        var text = new StringBuilder(200); GetWindowTextW(window, text, text.Capacity); if (text.ToString() != title) return true;
                        found = window; return false;
                    }, IntPtr.Zero);
                }
                return found;
            }

            private static IntPtr Child(IntPtr window, string kind, int id)
            {
                var found = IntPtr.Zero;
                EnumChildWindows(window, (child, _) => { if (Class(child) != kind || GetDlgCtrlID(child) != id) return true; found = child; return false; }, IntPtr.Zero);
                return found;
            }

            // writes the file in the name box and presses "Abrir"
            public static void Choose(IntPtr window, string file)
            {
                var box = Child(window, "Edit", 1148); var button = Child(window, "Button", 1); if (box == IntPtr.Zero || button == IntPtr.Zero) return;
                SendMessageW(box, 0x000C, IntPtr.Zero, file); PostMessageW(window, 0x0111, new IntPtr(1), button);
            }

            public static void Close(IntPtr window) { if (window != IntPtr.Zero) PostMessageW(window, 0x0010, IntPtr.Zero, IntPtr.Zero); }
        }
    }
}
