using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;
using LifeVerse.Shared.Updates;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// The new versions of the game: the platform is asked when the game opens and every minute at the entrance. A required version covers the entrance with <see cref="UpdateScreen"/>; an optional one is a notice
    /// there. One press downloads the installer, checks its SHA-256, runs it without questions and closes the game, and the installer opens the new one.
    /// </summary>
    public sealed partial class GameApp
    {
        public const float ReleaseEvery = 60f, ReleaseWait = 6f;

        /// <summary>What the platform said about a newer client (unknown until it answers).</summary>
        public UpdateCheck UpdateInfo { get; private set; }
        /// <summary>The screen of the new version (null until it is first needed).</summary>
        public UpdateScreen Updating { get; private set; }
        public bool UpdateShown => Updating != null && Updating.parent != null;
        /// <summary>What the last download of an update gave (for the checks).</summary>
        public DownloadResult UpdateDownloaded { get; private set; }

        /// <summary>How a downloaded installer is started, how the game is closed and where installers are kept (the checks replace them).</summary>
        public Func<string, bool> StartInstaller = UpdateDownloader.Install;
        public Action QuitGame = Application.Quit;
        public string UpdateFolder;

        private bool _releaseAnswered; private float _releaseClock;

        /// <summary>Where the version of the last installer started is noted: finding the same one still waiting means it did not get installed.</summary>
        private string AttemptFile => System.IO.Path.Combine(UpdateFolder ?? UpdateDownloader.DefaultFolder, "last-attempt.txt");

        private bool AttemptDidNotInstall()
        {
            try { return System.IO.File.Exists(AttemptFile) && System.IO.File.ReadAllText(AttemptFile).Trim() == UpdateInfo.Release.Latest; }
            catch (Exception exception) when (exception is System.IO.IOException || exception is UnauthorizedAccessException) { return false; }
        }

        private void NoteAttempt()
        {
            try { System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(AttemptFile)); System.IO.File.WriteAllText(AttemptFile, UpdateInfo.Release.Latest); }
            catch (Exception exception) when (exception is System.IO.IOException || exception is UnauthorizedAccessException) { Debug.LogWarning("[LifeVerse] atualização: " + exception.Message); }
        }

        /// <summary>Asks the platform which version is the current one.</summary>
        public void CheckRelease()
        {
            if (UpdateInfo == null) UpdateInfo = new UpdateCheck(Application.version);
            _releaseClock = Time.realtimeSinceStartup;
            Ui.Root.Then(_api.ApiAsync("GET", UpdateCheck.Route), r =>
            {
                _releaseAnswered = true; if (r.Status != 200 && UpdateInfo.Status != UpdateStatus.Unknown) return;   // a failed second look forgets nothing
                UpdateInfo.Apply(r.Status, r.Body); ShowUpdate();
            });
        }

        private bool NewerVersion => UpdateInfo != null && UpdateInfo.Status is UpdateStatus.Available or UpdateStatus.Required;

        private void ShowUpdate()
        {
            if (Login == null || UpdateInfo == null) return;
            Login.SetNews(NewerVersion ? new[] { UpdateInfo.Describe() } : new string[0]);
            Login.ShowUpdate(UpdateInfo.Describe(), UpdateInfo.Required, UpdateInfo.Release != null && UpdateInfo.Release.HasSafeDownloadLink, () => UpdateInfo.OpenDownload());
            if (NewerVersion) Login.InstallRequested = OpenUpdate; Login.ShowInstall(null, NewerVersion);
            if (UpdateShown)
            {
                if (Updating.Busy) return;
                if (!NewerVersion || Updating.Required && !UpdateInfo.Required) CloseUpdate();   // the version was taken back, or stopped being required
                else if (Updating.Latest != UpdateInfo.Release.Latest || Updating.Required != UpdateInfo.Required) OpenUpdate();
            }
            else if (UpdateInfo.Required) OpenUpdate();
        }

        /// <summary>Shows the screen of the new version over the entrance.</summary>
        public void OpenUpdate()
        {
            if (Current != Phase.Login || !NewerVersion) return;
            Updating ??= new UpdateScreen(Login.Background);
            if (!Updating.Busy)
            {
                Updating.Describe(UpdateInfo.Required, UpdateInfo.Current, UpdateInfo.Release.Latest, UpdateInfo.Release.Notes, UpdateInfo.Required ? () => QuitGame() : CloseUpdate);
                if (UpdateInfo.CanDownload)
                {
                    Updating.Offer("Atualizar agora", () => StartCoroutine(UpdateNow()));
                    if (AttemptDidNotInstall())
                    {
                        Updating.Say("A última tentativa não instalou a versão " + UpdateInfo.Release.Latest + ". Tente de novo e responda Sim quando o Windows pedir permissão. Se não der certo, baixe pelo navegador e instale.", true);
                        Updating.OfferBrowser(UpdateInfo.Release.HasSafeDownloadLink ? () => UpdateInfo.OpenDownload() : (Action)null);
                    }
                }
                else if (UpdateInfo.Release.HasSafeDownloadLink) { Updating.Say("Esta versão é baixada pelo navegador."); Updating.OfferBrowser(() => UpdateInfo.OpenDownload()); }
                else Updating.Say("O endereço da atualização ainda não foi publicado. Tente de novo mais tarde.", true);
            }
            if (Updating.parent == null) Ui.ScreenLayer.Add(Updating);
            Updating.BringToFront(); Updating.Primary.Focus();
        }

        public void CloseUpdate() => Updating?.RemoveFromHierarchy();

        /// <summary>Downloads the installer, checks it and runs it, closing the game. Without a published checksum the installer is only opened when the person presses again.</summary>
        public IEnumerator UpdateNow()
        {
            if (Updating == null || Updating.Busy || UpdateInfo?.Release == null) yield break;
            var url = UpdateInfo.Release.DownloadUrl; var checksum = UpdateInfo.Sha256; var folder = UpdateFolder ?? UpdateDownloader.DefaultFolder; var done = 0f;
            Updating.Working("Baixando a atualização…", 0f);
            // away from the main thread: there each piece of the file would wait for a frame
            var download = Task.Run(() => UpdateDownloader.DownloadAsync(url, checksum, folder, p => done = p));
            while (!download.IsCompleted) { Updating.Working("Baixando a atualização… " + Mathf.RoundToInt(done * 100f) + "%", done); yield return new WaitForSecondsRealtime(.2f); }
            var result = download.IsFaulted ? new DownloadResult { Message = "Não foi possível baixar: " + download.Exception?.GetBaseException().Message } : download.Result; UpdateDownloaded = result;
            if (!result.Ok)
            {
                Updating.Failed(result.Message); Updating.Offer("Tentar de novo", () => StartCoroutine(UpdateNow()));
                Updating.OfferBrowser(UpdateInfo.Release.HasSafeDownloadLink ? () => UpdateInfo.OpenDownload() : (Action)null); yield break;
            }
            if (checksum.Length == 0) { Updating.Ready(result.Message + " Pressione para abrir o instalador."); Updating.Offer("Abrir o instalador", () => Install(result.Path)); yield break; }
            Updating.Working("Responda Sim quando o Windows pedir permissão. O jogo fecha, instala e abre de novo.", 1f);
            yield return new WaitForSecondsRealtime(1.2f);
            Install(result.Path);
        }

        private void Install(string path)
        {
            if (StartInstaller(path)) { NoteAttempt(); QuitGame(); return; }
            Updating.Failed("A atualização não começou: é preciso responder Sim quando o Windows pedir permissão. O instalador está em " + path); Updating.Offer("Tentar de novo", () => Install(path));
        }

        /// <summary>Waits a little for the first answer about versions, so an old game does not slip in before it arrives.</summary>
        private IEnumerator ReleaseKnown()
        {
            var until = Time.realtimeSinceStartup + ReleaseWait;
            while (!_releaseAnswered && Time.realtimeSinceStartup < until) yield return null;
        }

        /// <summary>A version below the minimum of the platform cannot sign in: the person is shown the way to update.</summary>
        private bool UpdateBlocks() { if (UpdateInfo == null || !UpdateInfo.Required) return false; Login.Fail(UpdateInfo.Describe()); OpenUpdate(); return true; }
    }
}
