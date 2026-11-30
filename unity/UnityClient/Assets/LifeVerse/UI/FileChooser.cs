using System;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// Asks the person for a file of the computer: the "Abrir" window of Windows. Where that window does not exist (or fails to open) the game's own list
    /// (<see cref="FilePickerWindow"/>) is used. The window of Windows runs on a thread of its own, so the game keeps drawing and stays connected while it is open; the file
    /// chosen is handed over on the game's thread.
    /// </summary>
    public static class FileChooser
    {
        /// <summary>Whether the window of Windows is used (checks and tests replace it: nobody is there to answer it).</summary>
        public static Func<bool> UseSystem = DefaultUseSystem;
        /// <summary>The window itself: owner, title, extensions, first folder. Called outside the game's thread (tests replace it).</summary>
        public static Func<IntPtr, string, string[], string, WindowsFileDialog.Answer> Dialog = DefaultDialog;
        /// <summary>Where a refused file is explained to the person (the game's notices).</summary>
        public static Action<string> Tell = message => Debug.LogWarning("[LifeVerse] " + message);

        private static Thread _open;
        /// <summary>The window of Windows is open now.</summary>
        public static bool Waiting => _open != null && _open.IsAlive;

        public static bool DefaultUseSystem() => (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor) && !Application.isBatchMode;
        public static WindowsFileDialog.Answer DefaultDialog(IntPtr owner, string title, string[] extensions, string folder) => WindowsFileDialog.Show(owner, title, extensions, folder);

        /// <summary>Asks for a file with one of the <paramref name="extensions"/> (null: any) and calls <paramref name="chosen"/> with its path; nothing happens when the person gives up.</summary>
        public static void Open(UiRoot ui, string title, string[] extensions, Action<string> chosen, string start = null)
        {
            if (!UseSystem()) { new FilePickerWindow(ui, title, extensions, chosen, start).Open(); return; }
            if (Waiting) return;   // one window at a time
            var owner = IntPtr.Zero;
            try { owner = WindowsFileDialog.OwnWindow(); } catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException) { }
            var before = Screen.fullScreenMode; var exclusive = before == FullScreenMode.ExclusiveFullScreen;
            if (exclusive) Screen.fullScreenMode = FullScreenMode.FullScreenWindow;   // an exclusive full screen would hide the window
            var show = Dialog; var answer = new WindowsFileDialog.Answer(); Exception problem = null;
            var thread = new Thread(() => { try { answer = show(owner, title, extensions, start); } catch (Exception exception) { problem = exception; } }) { IsBackground = true, Name = "LifeVerse file window" };
            thread.SetApartmentState(ApartmentState.STA); _open = thread; thread.Start();
            IVisualElementScheduledItem watch = null;
            watch = ui.Root.schedule.Execute(() =>
            {
                if (thread.IsAlive) return;
                watch.Pause();
                if (exclusive) Screen.fullScreenMode = before;
                if (problem != null || answer.Path == null && answer.Error != 0)
                {
                    Debug.LogWarning("[LifeVerse] a janela de arquivos do Windows falhou: " + (problem != null ? problem.Message : "erro " + answer.Error));
                    new FilePickerWindow(ui, title, extensions, chosen, start).Open(); return;
                }
                if (answer.Path == null) return;
                var refusal = Refusal(answer.Path, extensions);
                if (refusal != null) Tell(refusal); else chosen(answer.Path);
            }).Every(50);
        }

        /// <summary>Why a chosen file cannot be used here, or null. The window of Windows lets a name of another kind be typed.</summary>
        public static string Refusal(string path, string[] extensions)
        {
            if (!File.Exists(path)) return "O arquivo não existe mais.";
            if (!FilePickerWindow.Matches(path, extensions)) return "Esse tipo de arquivo não é aceito aqui. Aceitos: " + string.Join(", ", extensions) + ".";
            return new FileInfo(path).Length > FilePickerWindow.MaxBytes ? "O arquivo passa de 100 MB, o limite da plataforma." : null;
        }
    }
}
