using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The "Abrir" window of Windows (comdlg32, part of the system). It holds the thread that calls it until the person answers, so the game calls it from a thread of its own
    /// (see <see cref="FileChooser"/>).
    /// </summary>
    public static class WindowsFileDialog
    {
        public const int BufferChars = 32768;

        /// <summary>What the person answered: the file, or no file with <see cref="Error"/> 0 (gave up) or the code of what went wrong.</summary>
        public struct Answer { public string Path; public int Error; }

        /// <summary>OPENFILENAMEW, field by field.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct OpenFileName
        {
            public int StructSize;
            public IntPtr Owner, Instance, Filter, CustomFilter;
            public int MaxCustomFilter, FilterIndex;
            public IntPtr File;
            public int MaxFile;
            public IntPtr FileTitle;
            public int MaxFileTitle;
            public IntPtr InitialDir, Title;
            public int Flags;
            public short FileOffset, FileExtension;
            public IntPtr DefaultExtension, CustomData, Hook, TemplateName, Reserved;
            public int Reserved2, FlagsEx;
        }

        // without a hook or a template, "explorer" gives the window Windows uses today; the folder of the game is never changed by it
        private const int HideReadOnly = 0x4, NoChangeDir = 0x8, PathMustExist = 0x800, FileMustExist = 0x1000, Explorer = 0x80000;
        private const int ApartmentThreaded = 0x2;

        [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetOpenFileName(ref OpenFileName dialog);
        [DllImport("comdlg32.dll")] private static extern int CommDlgExtendedError();
        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, int model);
        [DllImport("ole32.dll")] private static extern void CoUninitialize();
        [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        private delegate bool EachWindow(IntPtr window, IntPtr state);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EachWindow each, IntPtr state);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint which);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
        private const uint Owner = 4;

        /// <summary>
        /// The window the file window belongs to (it then stays above it): the active one of the calling thread, or, when another program has the focus at that moment, the visible
        /// window of this program. Zero when there is none.
        /// </summary>
        public static IntPtr OwnWindow()
        {
            var active = GetActiveWindow(); if (active != IntPtr.Zero) return active;
            var own = GetCurrentProcessId(); var found = IntPtr.Zero;
            EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out var process); if (process != own || !IsWindowVisible(window) || GetWindow(window, Owner) != IntPtr.Zero) return true;
                found = window; return false;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>The list of kinds the window offers: the name and the patterns, each ended by a zero, and one more zero at the end.</summary>
        public static string Filter(string[] extensions)
        {
            if (extensions == null || extensions.Length == 0) return "Todos os arquivos (*.*)\0*.*\0\0";
            var patterns = string.Join(";", extensions.Select(e => "*" + e));
            return "Arquivos aceitos (" + patterns + ")\0" + patterns + "\0\0";
        }

        /// <summary>Shows the window over <paramref name="owner"/>, starting in <paramref name="folder"/> when it exists.</summary>
        public static Answer Show(IntPtr owner, string title, string[] extensions, string folder)
        {
            var com = CoInitializeEx(IntPtr.Zero, ApartmentThreaded);
            IntPtr filter = IntPtr.Zero, file = IntPtr.Zero, directory = IntPtr.Zero, caption = IntPtr.Zero;
            try
            {
                filter = Marshal.StringToHGlobalUni(Filter(extensions));
                file = Marshal.AllocHGlobal(BufferChars * 2);
                Marshal.WriteInt16(file, 0);   // no name written yet
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) directory = Marshal.StringToHGlobalUni(Path.GetFullPath(folder));   // the window wants backslashes
                caption = Marshal.StringToHGlobalUni(title ?? "Abrir");
                var dialog = new OpenFileName
                {
                    StructSize = Marshal.SizeOf<OpenFileName>(), Owner = owner, Filter = filter, FilterIndex = 1, File = file, MaxFile = BufferChars,
                    InitialDir = directory, Title = caption, Flags = Explorer | FileMustExist | PathMustExist | NoChangeDir | HideReadOnly,
                };
                return GetOpenFileName(ref dialog) ? new Answer { Path = Marshal.PtrToStringUni(file) } : new Answer { Error = CommDlgExtendedError() };
            }
            finally
            {
                foreach (var memory in new[] { filter, file, directory, caption }) if (memory != IntPtr.Zero) Marshal.FreeHGlobal(memory);
                if (com >= 0) CoUninitialize();
            }
        }
    }
}
