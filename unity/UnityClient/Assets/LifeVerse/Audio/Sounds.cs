using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using LifeVerse.Shared.Audio;
using UnityEngine;
using UnityEngine.Networking;

namespace LifeVerse.Unity.Audio
{
    /// <summary>The recordings that come with the game (sneakers on concrete and a keyboard; the login theme is played by the game itself, from its resources). They are copied from assets/audio into StreamingAssets when the player is built and read from there once.</summary>
    public static class SoundLibrary
    {
        public const string Footsteps = "footsteps", Typing = "typing";
        private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();
        private static readonly Dictionary<string, string> Files = new Dictionary<string, string> { [Footsteps] = "footsteps_concrete.mp3", [Typing] = "keyboard_typing.mp3" };
        public static string Folder => Path.Combine(Application.streamingAssetsPath, "audio");
        public static AudioClip Get(string name) => Clips.TryGetValue(name, out var clip) ? clip : null;
        public static bool Has(string name) => Get(name) != null;
        public static bool FileExists(string name) => Files.TryGetValue(name, out var file) && File.Exists(Path.Combine(Folder, file));
        /// <summary>Puts a clip in place of a recording (tests give short synthetic ones; nothing needs the files).</summary>
        public static void Override(string name, AudioClip clip) { if (clip == null) Clips.Remove(name); else Clips[name] = clip; }
        public static void Forget() => Clips.Clear();

        public static IEnumerator Load(string name)
        {
            if (Has(name) || !FileExists(name)) yield break;
            using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(Path.Combine(Folder, Files[name])).AbsoluteUri, AudioType.MPEG);
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success) { Debug.LogWarning("[LifeVerse] som " + name + ": " + request.error); yield break; }
            var clip = DownloadHandlerAudioClip.GetContent(request); if (clip != null) { clip.name = name; Clips[name] = clip; }
        }

        public static IEnumerator LoadAll() { foreach (var name in Files.Keys) yield return Load(name); yield return LoadSteps(); }

        // ---- single steps, by ground (CC0 recordings: Fantozzi, TinyWorlds and Kenney; see assets/licenses/Steps-CC0.txt) ----
        /// <summary>The sets of single sounds in StreamingAssets/audio/steps ("soft_1.wav" …) and how many each has.</summary>
        public static readonly (string Name, int Count)[] StepSets = { (StepSet.Soft, 7), (StepSet.Hard, 7), (StepSet.Gravel, 1), (StepSet.Mud, 1), (StepSet.Floor, 12), (StepSet.Cloth, 4) };
        private static readonly Dictionary<string, List<AudioClip>> Sets = new Dictionary<string, List<AudioClip>>();
        private static readonly List<AudioClip> NoClips = new List<AudioClip>();
        /// <summary>The clips of a set (empty until loaded, or when its files are missing).</summary>
        public static IReadOnlyList<AudioClip> Set(string name) => Sets.TryGetValue(name, out var clips) ? clips : NoClips;
        /// <summary>Puts clips in place of a set (tests give short synthetic ones).</summary>
        public static void OverrideSet(string name, List<AudioClip> clips) { if (clips == null) Sets.Remove(name); else Sets[name] = clips; }

        public static IEnumerator LoadSteps()
        {
            foreach (var (name, count) in StepSets)
            {
                if (Set(name).Count > 0) continue; var clips = new List<AudioClip>();
                for (var i = 1; i <= count; i++)
                {
                    var path = Path.Combine(Folder, "steps", name + "_" + i + ".wav"); if (!File.Exists(path)) continue;
                    using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.WAV);
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success) { Debug.LogWarning("[LifeVerse] passo " + name + "_" + i + ": " + request.error); continue; }
                    var clip = DownloadHandlerAudioClip.GetContent(request); if (clip != null) { clip.name = name + "_" + i; clips.Add(clip); }
                }
                if (clips.Count > 0) Sets[name] = clips;
            }
        }

        private static AudioClip _rush, _splash;
        /// <summary>The air rushing past a body in flight, made here: two seconds of soft noise that loops without a seam (its end fades into its start).</summary>
        public static AudioClip Rush()
        {
            if (_rush != null) return _rush;
            const int rate = 22050; const int length = rate * 2, overlap = rate / 4; var raw = new float[length + overlap]; var random = new System.Random(77); float low = 0f, lower = 0f, gust = 0f;
            for (var i = 0; i < raw.Length; i++)
            {
                var white = (float)(random.NextDouble() * 2.0 - 1.0); low = Mathf.Lerp(low, white, .09f); lower = Mathf.Lerp(lower, low, .2f);   // the hiss taken off: a dark rush
                gust = .75f + .25f * Mathf.Sin(i * 2f * Mathf.PI / length * 3f);   // a slow swell, whole periods across the loop
                raw[i] = (lower * 2.4f + (low - lower) * .5f) * gust;
            }
            var data = new float[length];
            for (var i = 0; i < length; i++) data[i] = i < overlap ? Mathf.Lerp(raw[length + i], raw[i], i / (float)overlap) : raw[i];
            _rush = AudioClip.Create("flight-rush", length, 1, rate, false); _rush.SetData(data, 0); return _rush;
        }

        /// <summary>A stroke in the water, made here: a short slap and the wash after it.</summary>
        public static AudioClip Splash()
        {
            if (_splash != null) return _splash;
            const int rate = 22050; var data = new float[(int)(rate * .55f)]; var random = new System.Random(53); float low = 0f, band = 0f;
            for (var i = 0; i < data.Length; i++)
            {
                var t = i / (float)rate; var white = (float)(random.NextDouble() * 2.0 - 1.0); low = Mathf.Lerp(low, white, .35f); band = Mathf.Lerp(band, low, .5f);
                var slap = Mathf.Exp(-t * 38f) * (white - low) * .9f; var wash = Mathf.Exp(-Mathf.Pow((t - .12f) / .13f, 2f)) * band * 1.1f;
                var bubbles = Mathf.Exp(-t * 6f) * Mathf.Sin(2f * Mathf.PI * (380f + 160f * Mathf.Sin(t * 41f)) * t) * .08f;
                data[i] = (slap + wash + bubbles) * Mathf.Clamp01(t / .003f) * Mathf.Clamp01((.55f - t) / .06f);
            }
            _splash = AudioClip.Create("swim-stroke", data.Length, 1, rate, false); _splash.SetData(data, 0); return _splash;
        }


        private static AudioClip _thud;
        /// <summary>The thud of feet coming down, made here (no recording needed): a low knock that dies at once under a short scuff.</summary>
        public static AudioClip Thud()
        {
            if (_thud != null) return _thud;
            const int rate = 22050; var data = new float[(int)(rate * .32f)]; var random = new System.Random(41); var low = 0f; var phase = 0f;
            for (var i = 0; i < data.Length; i++)
            {
                var t = i / (float)rate; phase += 2f * Mathf.PI * Mathf.Lerp(105f, 48f, Mathf.Clamp01(t / .18f)) / rate;
                low = Mathf.Lerp(low, (float)(random.NextDouble() * 2.0 - 1.0), .22f);   // noise with the sharp edge taken off
                var attack = Mathf.Clamp01(t / .004f);
                data[i] = attack * (Mathf.Sin(phase) * Mathf.Exp(-t * 17f) * .75f + low * Mathf.Exp(-t * 34f) * .55f) * Mathf.Clamp01((.32f - t) / .03f);
            }
            _thud = AudioClip.Create("landing-thud", data.Length, 1, rate, false); _thud.SetData(data, 0); return _thud;
        }

        /// <summary>A clip made of a tone, for tests and as the fallback when a recording is missing.</summary>
        public static AudioClip Tone(string name, float seconds, float hertz, float volume = .2f, int rate = 22050)
        {
            var frames = Mathf.Max(1, (int)(seconds * rate)); var data = new float[frames]; for (var i = 0; i < frames; i++) data[i] = Mathf.Sin(2f * Mathf.PI * hertz * i / rate) * volume;
            var clip = AudioClip.Create(name, frames, 1, rate, false); clip.SetData(data, 0); return clip;
        }
    }

    /// <summary>The names of the sets of single sounds.</summary>
    public static class StepSet
    {
        /// <summary>Grass, earth, sand, snow, dry grass.</summary>
        public const string Soft = "soft";
        /// <summary>Rock.</summary>
        public const string Hard = "hard";
        public const string Gravel = "gravel", Mud = "mud";
        /// <summary>Anything built: a floor, a deck, a box.</summary>
        public const string Floor = "floor";
        /// <summary>Clothes rustling, for a jump.</summary>
        public const string Cloth = "cloth";
        /// <summary>Shallow water: the stroke sound, made here.</summary>
        public const string Water = "water";
    }

    /// <summary>Turning the bytes of a sound file (wav, mp3 or ogg) into a clip, and fetching a sound from the internet under the same rules as the island: https, no machine inside a network, no redirects, a size limit.</summary>
    public static class AudioDecode
    {
        public const int MaxBytes = 12 * 1024 * 1024;

        /// <summary>What the bytes are: "wav", "ogg", "mp3", or null when they are not a sound.</summary>
        public static string Sniff(byte[] b)
        {
            if (b == null || b.Length < 12) return null;
            if (b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'A' && b[10] == 'V' && b[11] == 'E') return "wav";
            if (b[0] == 'O' && b[1] == 'g' && b[2] == 'g' && b[3] == 'S') return "ogg";
            if (b[0] == 'I' && b[1] == 'D' && b[2] == '3') return "mp3";
            if (b[0] == 0xFF && (b[1] & 0xE0) == 0xE0) return "mp3";
            return null;
        }

        public static async Task<AudioClip> DecodeAsync(byte[] bytes, string name = "sound")
        {
            var kind = Sniff(bytes); if (kind == null || bytes.Length > MaxBytes) return null;
            if (kind == "wav")
            {
                var wav = WavReader.Read(bytes); if (wav == null || wav.Frames <= 0 || wav.Seconds > 600) return null;
                var clip = AudioClip.Create(name, wav.Frames, wav.Channels, wav.SampleRate, false); clip.SetData(wav.Samples, 0); return clip;
            }
            string path; using (var sha = SHA256.Create()) path = Path.Combine(Application.temporaryCachePath, "lvaudio", BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").Substring(0, 24) + "." + kind);
            try { Directory.CreateDirectory(Path.GetDirectoryName(path)); if (!File.Exists(path)) File.WriteAllBytes(path, bytes); } catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { return null; }
            var source = new TaskCompletionSource<AudioClip>(); var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, kind == "ogg" ? AudioType.OGGVORBIS : AudioType.MPEG);
            request.SendWebRequest().completed += _ => { try { source.TrySetResult(request.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(request) : null); } finally { request.Dispose(); } };
            var decoded = await source.Task; if (decoded != null) decoded.name = name; return decoded;
        }

        /// <summary>Null when the address may be fetched (https, public name, mp3 or ogg), otherwise why not.</summary>
        public static string Refuse(string url) => LifeVerse.Shared.Land.LandMediaUrl.Check(url);

        /// <summary>The bytes of a file on the internet, or null (refused address, failure, too big, not a sound). Redirects are not followed.</summary>
        public static Task<byte[]> Fetch(string url)
        {
            var source = new TaskCompletionSource<byte[]>(); if (Refuse(url) != null) { source.SetResult(null); return source.Task; }
            var request = UnityWebRequest.Get(url); request.timeout = 20; request.redirectLimit = 0; request.downloadHandler = new DownloadHandlerBuffer();
            request.SendWebRequest().completed += _ =>
            {
                try { var ok = request.result == UnityWebRequest.Result.Success && request.downloadedBytes <= MaxBytes; var data = ok ? request.downloadHandler.data : null; source.TrySetResult(data != null && Sniff(data) != null ? data : null); }
                finally { request.Dispose(); }
            };
            return source.Task;
        }
    }
}
