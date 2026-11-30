using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using LifeVerse.Unity.UI;
using NUnit.Framework;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The "Abrir" window of Windows: what is handed to it, what is accepted from it and, on request, the window itself.</summary>
    public sealed class FileDialogTests
    {
        [Test]
        public void TheStructureAndTheListOfKindsAreWhatWindowsExpects()
        {
            Assert.AreEqual(IntPtr.Size == 8 ? 152 : 88, Marshal.SizeOf<WindowsFileDialog.OpenFileName>());
            Assert.AreEqual("Arquivos aceitos (*.png;*.jpg)\0*.png;*.jpg\0\0", WindowsFileDialog.Filter(new[] { ".png", ".jpg" }));
            Assert.AreEqual("Todos os arquivos (*.*)\0*.*\0\0", WindowsFileDialog.Filter(null));
            // the zeros inside the list have to reach Windows
            var filter = WindowsFileDialog.Filter(new[] { ".glb" }); var memory = Marshal.StringToHGlobalUni(filter);
            try { Assert.AreEqual(filter, Marshal.PtrToStringUni(memory, filter.Length)); } finally { Marshal.FreeHGlobal(memory); }
        }

        [Test]
        public void AChosenFileIsCheckedBeforeItIsUsed()
        {
            var folder = Path.Combine(Path.GetTempPath(), "lv-file-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            try
            {
                var model = Path.Combine(folder, "cadeira.GLB"); File.WriteAllBytes(model, new byte[] { 1, 2, 3 });
                Assert.IsNull(FileChooser.Refusal(model, new[] { ".glb" })); Assert.IsNull(FileChooser.Refusal(model, null));
                StringAssert.Contains("não é aceito", FileChooser.Refusal(model, new[] { ".zip" }));
                StringAssert.Contains("não existe", FileChooser.Refusal(Path.Combine(folder, "nada.glb"), null));
                var big = Path.Combine(folder, "grande.glb"); using (var stream = File.Create(big)) stream.SetLength(FilePickerWindow.MaxBytes + 1);
                StringAssert.Contains("100 MB", FileChooser.Refusal(big, null));
            }
            finally { Directory.Delete(folder, true); }
        }

        // ---- the window itself: it appears on the screen for a moment, so it only runs when asked for by name ----

        private delegate bool EachWindow(IntPtr window, IntPtr state);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EachWindow each, IntPtr state);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr window, StringBuilder text, int most);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr first, IntPtr second);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EachWindow each, IntPtr state);
        [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr window, StringBuilder text, int most);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageW(IntPtr window, uint message, IntPtr first, string text);
        private const uint Close = 0x0010, Command = 0x0111, SetText = 0x000C;
        private const int NameBox = 1148, OpenButton = 1;   // the controls of the window of Windows

        private static IntPtr Child(IntPtr window, string kind, int id)
        {
            var found = IntPtr.Zero;
            EnumChildWindows(window, (child, _) =>
            {
                var text = new StringBuilder(100); GetClassNameW(child, text, text.Capacity); if (text.ToString() != kind || GetDlgCtrlID(child) != id) return true;
                found = child; return false;
            }, IntPtr.Zero);
            return found;
        }

        [StructLayout(LayoutKind.Sequential)] private struct Message { public IntPtr Window; public uint Id; public IntPtr First, Second; public uint Time; public int X, Y; }
        [DllImport("user32.dll")] private static extern bool PeekMessageW(out Message message, IntPtr window, uint from, uint to, uint remove);
        [DllImport("user32.dll")] private static extern bool TranslateMessage(ref Message message);
        [DllImport("user32.dll")] private static extern IntPtr DispatchMessageW(ref Message message);

        // waits as the game does, answering the messages of this thread: the window of Windows may ask something of it while opening or closing
        private static void Pump(Thread other, int milliseconds)
        {
            var clock = Stopwatch.StartNew();
            while (other.IsAlive && clock.ElapsedMilliseconds < milliseconds)
            {
                while (PeekMessageW(out var message, IntPtr.Zero, 0, 0, 1)) { TranslateMessage(ref message); DispatchMessageW(ref message); }
                Thread.Sleep(10);
            }
        }

        private static IntPtr Find(string title)
        {
            var found = IntPtr.Zero; var own = (uint)Process.GetCurrentProcess().Id;
            EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out var process); if (process != own || !IsWindowVisible(window)) return true;
                var text = new StringBuilder(200); GetWindowTextW(window, text, text.Capacity); if (text.ToString() != title) return true;
                found = window; return false;
            }, IntPtr.Zero);
            return found;
        }

        // shows the window, waits for it, answers it as a person would (writes the file and presses "Abrir", or closes it when there is no file) and returns what it said
        private static WindowsFileDialog.Answer Answered(string title, string folder, string file)
        {
            var answer = new WindowsFileDialog.Answer { Error = -1 }; Exception problem = null;
            var thread = new Thread(() => { try { answer = WindowsFileDialog.Show(IntPtr.Zero, title, new[] { ".glb" }, folder); } catch (Exception e) { problem = e; } }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA); thread.Start();
            var clock = Stopwatch.StartNew(); var window = IntPtr.Zero;
            while (window == IntPtr.Zero && thread.IsAlive && clock.Elapsed.TotalSeconds < 20) { Pump(thread, 100); window = Find(title); }
            var seen = window != IntPtr.Zero;
            for (var attempt = 0; attempt < 10 && thread.IsAlive && seen; attempt++)
            {
                Pump(thread, 800);
                if (file == null) PostMessageW(window, Close, IntPtr.Zero, IntPtr.Zero);
                else
                {
                    var box = Child(window, "Edit", NameBox); var button = Child(window, "Button", OpenButton);
                    if (box != IntPtr.Zero && button != IntPtr.Zero) { SendMessageW(box, SetText, IntPtr.Zero, file); PostMessageW(window, Command, new IntPtr(OpenButton), button); }
                }
                Pump(thread, 800);
            }
            var answered = !thread.IsAlive;
            if (!answered && seen) { PostMessageW(window, Close, IntPtr.Zero, IntPtr.Zero); Pump(thread, 5000); }
            Assert.IsNull(problem, problem?.ToString()); Assert.IsTrue(seen, "a janela do Windows não apareceu (erro " + answer.Error + ")"); Assert.IsTrue(answered, "a janela não respondeu");
            return answer;
        }

        [Test, Explicit("abre a janela de arquivos do Windows na tela")]
        public void TheWindowOfWindowsOpensAndHandsOverTheFile()
        {
            var folder = Path.Combine(Path.GetTempPath(), "lv-janela-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            try
            {
                var file = Path.Combine(folder, "modelo de teste ç.glb"); File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
                var chosen = Answered("LifeVerse teste escolher " + Guid.NewGuid().ToString("N"), folder, file);
                Assert.AreEqual(file, chosen.Path); Assert.AreEqual(0, chosen.Error);
                var given = Answered("LifeVerse teste desistir " + Guid.NewGuid().ToString("N"), folder.Replace(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), null);
                Assert.IsNull(given.Path); Assert.AreEqual(0, given.Error);
            }
            finally { Directory.Delete(folder, true); }
        }
    }
}
