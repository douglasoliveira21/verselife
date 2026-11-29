using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

namespace LifeVerse.Unity.EditorTools
{
    /// <summary>
    /// Turns the numbered pictures a recording made (frame-0000.jpg …) into an MP4 film, with the encoder of the editor (nothing else to install):
    ///   Unity.exe -batchmode -quit -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.VideoFromFrames.Run -lifeverse-frames C:\out\frames -lifeverse-video C:\out\film.mp4
    /// </summary>
    public static class VideoFromFrames
    {
        public const int Rate = 30;

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            string Value(string flag) { var at = Array.IndexOf(args, flag); return at >= 0 && at + 1 < args.Length ? args[at + 1] : null; }
            var folder = Value("-lifeverse-frames"); var output = Value("-lifeverse-video");
            if (folder == null || output == null) { Debug.LogError("[LifeVerse] vídeo: falta -lifeverse-frames ou -lifeverse-video"); EditorApplication.Exit(2); return; }
            var frames = Directory.GetFiles(folder, "frame-*.jpg").OrderBy(path => path, StringComparer.Ordinal).ToArray();
            if (frames.Length == 0) { Debug.LogError("[LifeVerse] vídeo: nenhum quadro em " + folder); EditorApplication.Exit(2); return; }
            var loaded = new Texture2D(2, 2); loaded.LoadImage(File.ReadAllBytes(frames[0])); var width = loaded.width; var height = loaded.height;
            var picture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var attributes = new VideoTrackAttributes { frameRate = new MediaRational(Rate), width = (uint)width, height = (uint)height, includeAlpha = false };
            using (var encoder = new MediaEncoder(output, attributes))
                foreach (var path in frames)
                {
                    loaded.LoadImage(File.ReadAllBytes(path)); picture.SetPixels32(loaded.GetPixels32()); picture.Apply(false);
                    if (!encoder.AddFrame(picture)) { Debug.LogError("[LifeVerse] vídeo: o quadro não foi aceito: " + path); EditorApplication.Exit(1); return; }
                }
            Debug.Log($"[LifeVerse] Vídeo de {frames.Length} quadros em {output}"); EditorApplication.Exit(0);
        }
    }
}
