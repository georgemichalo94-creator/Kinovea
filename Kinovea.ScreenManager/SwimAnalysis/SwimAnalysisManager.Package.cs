#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Kinovea.Services;
using Kinovea.Video;
using Newtonsoft.Json.Linq;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.10.0) «📦 Δημιουργία αποστολής»: the package for the coaches. The PDF of the report is asked like with the PDF button, with the
    /// PDF itself and the emails of the athlete's coaches in the answer (Apps Script 2.10.0, which also puts it in the KOE App), while
    /// the video of the race is made with the graphics of the analysis (the frames of the video export, given to ffmpeg: an MP4 at
    /// most 1280 wide); then the preview and OK: the sending with Smash. The files stay in a folder per competition and club.
    /// (2.16.4) With a group of screens (two or more with a video), the video of all of them together (RenderPackageGroupVideo).
    /// </summary>
    public partial class SwimAnalysisManager
    {
        /// <summary>The Apps Script that gives the PDF and the coaches' emails for the package (and puts the PDF in the KOE App).</summary>
        private static readonly Version packageBackend = new Version(2, 10, 0);

        /// <summary>Seconds of the video before the start signal and after the finish (a race); before the first and after the last mark (technique).</summary>
        private const double PackageBefore = 3.0;
        private const double PackageAfter = 4.0;
        private const double PackageTechMargin = 2.0;

        /// <summary>The pictures of the video in the preview (at most).</summary>
        private const int PackageThumbs = 8;

        /// <summary>The package being made (null: none).</summary>
        private PackageJob packageJob;

        /// <summary>The frames of the package are being drawn: the graphics of the analysis on them, whatever is chosen for the video.</summary>
        private volatile bool packageRendering;

        /// <summary>
        /// The packages whose PDF was asked and has not come yet, by race, with the time they asked (also after their window closed: the PDF
        /// still goes into their folder and does not open in the browser). Forgotten after PackagePdfMinutes or at the PDF button.
        /// </summary>
        private readonly Dictionary<string, KeyValuePair<SwimPackage, DateTime>> packagePdfPending = new Dictionary<string, KeyValuePair<SwimPackage, DateTime>>();
        private const double PackagePdfMinutes = 15;

        private sealed class PackageJob
        {
            public string RaceId;
            public SwimPackage Package;
            public FormSwimPackage Form;
        }

        /// <summary>A package can be made now: a race with its video, no reading of the video running, no other package.</summary>
        public bool CanCreatePackage
        {
            get { return Race != null && HasVideo && Timing.IsValid && !ReadingBusy && packageJob == null; }
        }

        /// <summary>
        /// «📦 Δημιουργία αποστολής»: the PDF asked (when the Google Sheet is connected) and the video made with the graphics, in the
        /// window of the package (progress, then preview); OK there opens the sending with Smash.
        /// </summary>
        public void CreatePackage()
        {
            if (Race == null)
                return;

            if (packageJob != null)
            {
                if (packageJob.Form != null && !packageJob.Form.IsDisposed)
                    packageJob.Form.Activate();
                return;
            }

            // (2.24.3) A package made before, its video still in its folder: its window opens as it is, nothing made again; «Νέα
            // δημιουργία» there makes it again.
            SwimPackage ready = SwimPackage.Ready(Race, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe"));
            if (ready != null && !OpenReadyPackage(Race, ready))
                return;

            if (!HasVideo)
            {
                Status(SwimLang.T("Η αποστολή χρειάζεται το βίντεο της ανάλυσης ανοιχτό."), true);
                return;
            }

            if (ReadingBusy)
            {
                Status(SwimLang.T("Η αποστολή γίνεται μόλις τελειώσει η ανάγνωση του βίντεο."), true);
                return;
            }

            if (!Timing.IsValid)
            {
                Status(SwimLang.T("Δεν είναι γνωστός ο ρυθμός καρέ του βίντεο: η αποστολή δεν μπορεί να γίνει."), true);
                return;
            }

            string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
            if (!File.Exists(ffmpeg))
            {
                Status(SwimLang.T("Δεν βρέθηκε το ffmpeg.exe δίπλα στο πρόγραμμα: το βίντεο της αποστολής δεν μπορεί να γίνει."), true);
                return;
            }

            long from, to;
            PackageRange(out from, out to);
            if (to <= from)
            {
                Status(SwimLang.T("Δεν υπάρχει βίντεο για την αποστολή (η ζώνη εργασίας είναι άδεια)."), true);
                return;
            }

            SwimRace race = Race;
            SwimPackage package = SwimPackage.For(race, Settings);
            try
            {
                Directory.CreateDirectory(package.Folder);
            }
            catch (Exception e)
            {
                Status(SwimLang.T("Ο φάκελος της αποστολής δεν έγινε: ") + e.Message, true);
                return;
            }

            // (2.16.4) With a group of screens (two or more with a video), the video of the package is the video of all of them together:
            // joined in the shape of their videos as the snapshots of the group, at the same moment, with the graphics where the group shows
            // them and the sound of the video of the analysis.
            List<PlayerScreenUserInterface> groupScreens = InGroup ? GroupScreens : null;
            bool group = groupScreens != null && groupScreens.Count >= 2;
            int screens = group ? groupScreens.Count : 1;
            package.VideoScreens = screens;

            package.Subject = SwimPackage.SubjectFor(race);
            package.Body = SwimPackage.BodyFor(race, Computed, false, Settings.PackageSignature, screens);
            // (2.24.3) The package the race knew: it stays the one it knows when no new video is made.
            string folderBefore = race.PackageFolder, baseBefore = race.PackageBase, madeBefore = race.PackageMade;
            race.PackageFolder = package.Folder;
            race.PackageBase = package.BaseName;
            race.PackageMade = DateTime.Now.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
            MarkDirty();

            PackageJob job = new PackageJob { RaceId = race.Id, Package = package };
            packageJob = job;

            // The PDF as with the PDF button (its graphics and charts first), with the PDF and the coaches' emails in the answer.
            if (Settings.IsConfigured)
            {
                package.PdfWaiting = true;

                // (2.39.0) The slides of the race with its pages (the 2nd version, printed here): at the end of the video and for the
                // social media; the picture of their cover from the video (the entry of the start). (2.53.0) And the slides of a technique
                // analysis (the starts and the turns of a training video), with the PDF of its sheet (the Apps Script 2.39.0); their cover
                // the entry of its best start, else the push-off of its best turn.
                package.Technique = race.IsTraining;
                package.SlidesWanted = Settings.PackageSlides && (WantsV2(race) || WantsTechSlides(race));
                package.SlidesWaiting = package.SlidesWanted;
                package.CoverTimestamp = package.SlidesWanted ? CoverMoment(race) : long.MinValue;
                packagePdfPending[race.Id] = new KeyValuePair<SwimPackage, DateTime>(package, DateTime.Now);
                SendByUser(true);
            }
            else
            {
                package.PdfNote = SwimLang.T("Χωρίς σύνδεση με το Google Sheet (καρτέλα «Σύνδεση»): η αποστολή χωρίς PDF.");
            }

            List<KeyValuePair<long, string>> moments = PackageMoments(race, from, to);
            Form owner = player != null && !player.IsDisposed ? player.FindForm() : null;
            FormSwimPackage form = new FormSwimPackage(package, race.DisplayName, Settings.PackageSignature,
                worker => group ? RenderPackageGroupVideo(package, groupScreens, from, to, moments, worker) : RenderPackageVideo(package, from, to, moments, worker),
                () =>
                {
                    packageRendering = true;
                    if (group)
                    {
                        // The graphics drawn by the video of the group (on the screen chosen or on the panel), not by the export of each screen.
                        suppressExportOverlay = true;
                        foreach (PlayerScreenUserInterface s in groupScreens)
                            s.BeforeExportVideo();
                    }
                    else
                    {
                        player.BeforeExportVideo();
                    }
                },
                () =>
                {
                    packageRendering = false;
                    if (group)
                    {
                        suppressExportOverlay = false;
                        GiveScreensBack(groupScreens);
                    }
                    else
                    {
                        frameServer.VideoReader.AfterFrameEnumeration();
                        if (player != null && !player.IsDisposed)
                            player.AfterExportVideo();
                    }
                },
                () => RetryPackagePdf(job),
                (archived, signature) => SwimPackage.BodyFor(race, Computed, archived, signature, screens));
            job.Form = form;

            // (2.25.0) «Συνέχισε με άλλον αθλητή»: the package finishes in the background with its screens, the next athlete on new screens
            // (SwimAnalysisManager.Background.cs). Kinovea's question for drawings not saved cancelled: back in the window.
            form.AllowBackground = ScreensLendAsked != null;
            form.QueueTitle = race.DisplayName;
            List<PlayerScreenUserInterface> lent = group ? groupScreens : new List<PlayerScreenUserInterface> { player };
            DialogResult result;
            bool inBackground = false;
            try
            {
                while (true)
                {
                    result = owner != null ? form.ShowDialog(owner) : form.ShowDialog();
                    if (result != DialogResult.Ignore || !form.Background)
                        break;
                    if (ToBackground(job, form, race, package, owner, lent, folderBefore, baseBefore, madeBefore))
                    {
                        inBackground = true;
                        break;
                    }

                    form.StayHere();
                }
            }
            finally
            {
                if (!inBackground)
                {
                    job.Form = null;
                    packageJob = null;
                    packageRendering = false;
                    suppressExportOverlay = false;
                }
            }

            if (inBackground)
                return;

            if (!string.Equals(form.Signature, Settings.PackageSignature ?? "", StringComparison.Ordinal))
            {
                Settings.PackageSignature = form.Signature;
                SaveSettingsQuietly();
            }

            bool cancelled = form.VideoCancelled;
            form.Dispose();
            if (cancelled || !package.VideoReady)
            {
                race.PackageFolder = folderBefore;
                race.PackageBase = baseBefore;
                race.PackageMade = madeBefore;
                MarkDirty();
            }

            if (cancelled)
            {
                Status(SwimLang.T("Η αποστολή σταμάτησε."), false);
                return;
            }

            // (2.24.3) What the window of the package shows again without making it.
            if (package.VideoReady)
                RememberPackage(race, package);

            if (result != DialogResult.OK)
            {
                Status(string.Format(SwimLang.T("Η αποστολή είναι στον φάκελο «{0}»."), package.Folder), false);
                return;
            }

            SendWithSmash(race, package);
        }

        /// <summary>
        /// (2.24.3) The window of the package made before for a race, as it is: its video, its PDF and its message in its folder, the
        /// pictures of the video by ffmpeg, a line on top with when it was made (amber when the analysis changed after it). OK sends it with
        /// Smash as always. True when the analyst asks for it to be made again («Νέα δημιουργία»).
        /// </summary>
        private bool OpenReadyPackage(SwimRace race, SwimPackage package)
        {
            bool? changed = SwimPackage.ChangedSince(race);
            int screens = package.VideoScreens;
            if (!package.MessageKept)
            {
                package.Subject = SwimPackage.SubjectFor(race);
                package.Body = SwimPackage.BodyFor(race, Computed, package.Archived == true, Settings.PackageSignature, screens);
            }

            if (!package.PdfReady && string.IsNullOrEmpty(package.PdfUrl))
                package.PdfUrl = race.LastPdfUrl;

            Form owner = player != null && !player.IsDisposed ? player.FindForm() : null;
            FormSwimPackage form = new FormSwimPackage(package, race.DisplayName, Settings.PackageSignature, null, null, null, null,
                (archived, signature) => SwimPackage.BodyFor(race, Computed, archived, signature, screens));
            form.ShowReady(race.PackageMade, changed, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe"));
            PackageJob job = new PackageJob { RaceId = race.Id, Package = package, Form = form };
            packageJob = job;
            DialogResult result;
            try
            {
                result = owner != null ? form.ShowDialog(owner) : form.ShowDialog();
            }
            finally
            {
                job.Form = null;
                packageJob = null;
            }

            if (!string.Equals(form.Signature, Settings.PackageSignature ?? "", StringComparison.Ordinal))
            {
                Settings.PackageSignature = form.Signature;
                SaveSettingsQuietly();
            }

            bool remake = form.Remake;
            form.Dispose();
            if (remake)
                return true;

            if (result == DialogResult.OK)
                SendWithSmash(race, package);
            else
                Status(string.Format(SwimLang.T("Η αποστολή είναι στον φάκελο «{0}»."), package.Folder), false);
            return false;
        }

        /// <summary>
        /// (2.24.3) What a race keeps about its package when it is made, for its window without making it again: the signature of the
        /// analysis, its video, the moments of its pictures and the line of the KOE App.
        /// </summary>
        private void RememberPackage(SwimRace race, SwimPackage package)
        {
            SwimPackageInfo info = new SwimPackageInfo
            {
                Seconds = package.VideoSeconds,
                Width = package.VideoSize.Width,
                Height = package.VideoSize.Height,
                Sound = package.VideoHasSound,
                Screens = Math.Max(1, package.VideoScreens),
                Archived = package.Archived,
                ArchiveNote = package.ArchiveNote
            };
            foreach (SwimPackageThumb t in package.Thumbs)
                info.Pictures.Add(new SwimPackageMoment { Seconds = Math.Max(0, t.Seconds), Label = t.Label ?? "" });
            race.PackageInfo = info;

            // The evaluations the program keeps up to date at each sending (its PDF may be asked after this): up to date before the
            // signature, so that they do not count as a change.
            if (race == Race && MergeOldTechEvals() + UpdateAutoEvals() > 0 && form != null)
                form.RefreshData();
            try
            {
                info.Sig = SwimPackage.Signature(race);
            }
            catch (Exception e)
            {
                log.Error("Could not sign the analysis of the package.", e);
            }

            MarkDirty();
        }

        /// <summary>OK of the window of the package: Smash in the browser, the emails in the clipboard for its first field, and the window with the files and the texts.</summary>
        private void SendWithSmash(SwimRace race, SwimPackage package)
        {
            try
            {
                if (package.Recipients.Count > 0)
                    Clipboard.SetText(string.Join(", ", package.Recipients.ToArray()));
            }
            catch (Exception e)
            {
                log.Error("Could not copy the recipients of the package.", e);
            }

            FormSwimPackage.Open("https://fromsmash.com/");
            FormSwimSmash smash = new FormSwimSmash(package, () => PackageSent(race, package));
            smash.Show();
            Status(SwimLang.T("📤 Smash: σύρε τα αρχεία από το παράθυρο της αποστολής στη σελίδα, επικόλλησε τα email (είναι ήδη στο πρόχειρο) και πάτα Αποστολή."), false);
        }

        /// <summary>The settings saved without a message (the signature of the messages).</summary>
        private void SaveSettingsQuietly()
        {
            try
            {
                Settings.Save();
            }
            catch (Exception e)
            {
                log.Error("Could not save the settings of the swim analysis.", e);
            }
        }

        /// <summary>«✓ Στάλθηκε» in the window of Smash: kept with the race.</summary>
        private void PackageSent(SwimRace race, SwimPackage package)
        {
            race.PackageSent = DateTime.Now.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
            MarkDirty();
            Status(string.Format(SwimLang.T("✓ Η αποστολή σημειώθηκε ως σταλμένη ({0})."), race.PackageSent), false);
        }

        /// <summary>The PDF asked again from the window of the package (after an error of the sending).</summary>
        private void RetryPackagePdf(PackageJob job)
        {
            if (packageJob != job || Race == null || Race.Id != job.RaceId || !Settings.IsConfigured)
                return;
            job.Package.PdfError = null;
            job.Package.PdfWaiting = true;

            // (2.39.0) The slides asked again with it, when they did not come.
            if (job.Package.SlidesWanted && !job.Package.SlidesShooting && job.Package.Slides.Count == 0)
            {
                job.Package.SlidesWaiting = true;
                job.Package.SlidesNote = null;
            }

            packagePdfPending[job.RaceId] = new KeyValuePair<SwimPackage, DateTime>(job.Package, DateTime.Now);
            SendByUser(true);
        }

        /// <summary>
        /// The PDF buttons: the parts of the PDF are chosen (2.11.0: short analysis, full, both), then the PDF of the race opens as always
        /// (a package that still waited for it lets it go).
        /// </summary>
        public void PdfByUser()
        {
            if (Race != null && !Race.IsTraining && Settings.IsConfigured && !ChoosePdfParts())
                return;
            if (Race != null && packageJob == null)
                packagePdfPending.Remove(Race.Id);
            SendByUser(true);
        }

        /// <summary>(2.11.0) The parts of the PDF chosen by the analyst, kept in the settings (the package uses them too). False: cancelled.</summary>
        private bool ChoosePdfParts()
        {
            Form owner = player != null && !player.IsDisposed ? player.FindForm() : null;
            using (FormSwimPdfChoice choice = new FormSwimPdfChoice(Settings.PdfShort, Settings.PdfFull, Settings.PdfSeparate))
            {
                DialogResult result = owner != null ? choice.ShowDialog(owner) : choice.ShowDialog();
                if (result != DialogResult.OK || (!choice.Short && !choice.Full))
                    return false;
                // (2.12.0) The two files stay chosen while one part only is (they come back with both).
                bool separate = choice.Short && choice.Full ? choice.Separate : Settings.PdfSeparate;
                if (choice.Short != Settings.PdfShort || choice.Full != Settings.PdfFull || separate != Settings.PdfSeparate)
                {
                    Settings.PdfShort = choice.Short;
                    Settings.PdfFull = choice.Full;
                    Settings.PdfSeparate = separate;
                    SaveSettingsQuietly();
                }

                return true;
            }
        }

        /// <summary>The package of a race that waits for its PDF (null: none, or asked too long ago).</summary>
        private SwimPackage PackageWaitingPdf(SwimRace race)
        {
            KeyValuePair<SwimPackage, DateTime> pending;
            if (race == null || !packagePdfPending.TryGetValue(race.Id, out pending))
                return null;
            if ((DateTime.Now - pending.Value).TotalMinutes > PackagePdfMinutes && (packageJob == null || packageJob.RaceId != race.Id))
            {
                packagePdfPending.Remove(race.Id);
                return null;
            }

            return pending.Key;
        }

        /// <summary>The flags of the requests of a race while its package waits for the PDF: the PDF itself and the coaches' emails.</summary>
        private JObject PackageFlags(SwimRace race)
        {
            SwimPackage p = PackageWaitingPdf(race);
            if (p == null)
                return null;
            JObject flags = new JObject();
            flags["pdfData"] = true;
            flags["coaches"] = true;

            // (2.39.0) The slides of the race with its pages (the Apps Script 2.26.0).
            if (p.SlidesWanted && p.SlidesWaiting && !p.SlidesShooting)
                flags["slides"] = true;
            return flags;
        }

        /// <summary>
        /// The answer of the PDF of a race whose package waits for it: the PDF into the folder (not opened in the browser), the coaches'
        /// emails as the recipients, the line of the KOE App (in the window of the package, or in the status when it is closed). False
        /// when it is not for a package (the PDF opens as always).
        /// </summary>
        private bool PackageTakesPdf(SwimRace race, SwimSheetResult result)
        {
            SwimPackage p = PackageWaitingPdf(race);
            if (p == null)
                return false;

            packagePdfPending.Remove(race.Id);
            PackageJob job = packageJob != null && packageJob.Package == p ? packageJob : null;
            p.PdfWaiting = false;
            p.PdfError = null;
            p.PdfUrl = result.PdfUrl;

            // (2.39.0) The PDF of the sheet (the pages were not printed here, an older Apps Script): no slides come. (2.53.0) A technique
            // analysis: its slides come with the PDF of its sheet (the Apps Script 2.39.0), made pictures here.
            if (p.SlidesWaiting && !p.SlidesShooting)
            {
                if (race.IsTraining)
                {
                    TechSlidesOf(race, p, result.Raw);
                }
                else
                {
                    p.SlidesWaiting = false;
                    p.SlidesNote = SwimLang.T("Χωρίς διαφάνειες: το PDF έγινε από το φύλλο (οι διαφάνειες έρχονται με τη νέα αναφορά).");
                }
            }
            JObject pdf = result.Raw != null ? result.Raw["pdf"] as JObject : null;
            string data = pdf != null ? pdf.Value<string>("data") : null;
            if (!string.IsNullOrEmpty(data))
            {
                try
                {
                    WritePackagePdf(p, Convert.FromBase64String(data));
                }
                catch (Exception e)
                {
                    log.Error("Could not write the PDF of the package.", e);
                    p.PdfError = SwimLang.T("Το PDF δεν γράφτηκε στον φάκελο: ") + e.Message;
                }

                // (2.12.0) The short analysis in its own file («σε δύο αρχεία»); without it, one of an earlier package goes.
                JObject pdfShort = result.Raw != null ? result.Raw["pdfShort"] as JObject : null;
                string shortData = pdfShort != null ? pdfShort.Value<string>("data") : null;
                p.PdfShortReady = false;
                try
                {
                    if (!string.IsNullOrEmpty(shortData))
                        WritePackagePdfShort(p, Convert.FromBase64String(shortData));
                    else if (!string.IsNullOrEmpty(p.PdfShortPath) && File.Exists(p.PdfShortPath))
                        File.Delete(p.PdfShortPath);
                }
                catch (Exception e)
                {
                    log.Error("Could not write the short PDF of the package.", e);
                    if (!string.IsNullOrEmpty(shortData))
                        p.PdfError = SwimLang.T("Το PDF δεν γράφτηκε στον φάκελο: ") + e.Message;
                }
            }
            else
            {
                string version = result.Raw != null ? result.Raw.Value<string>("version") : null;
                p.PdfNote = string.Format(SwimLang.T("Το Apps Script του KOE App είναι η έκδοση {0}: το PDF δεν έρχεται στον φάκελο («Άνοιγμα PDF» το ανοίγει από το Drive). Βάλε την έκδοση {1} (δες τον οδηγό, «Ενημέρωση του script»)."),
                    string.IsNullOrEmpty(version) ? "?" : version, packageBackend.ToString(3));
            }

            JArray coaches = result.Raw != null ? result.Raw["coaches"] as JArray : null;
            if (coaches != null)
            {
                foreach (string email in coaches.Select(c => (string)c).Where(c => !string.IsNullOrWhiteSpace(c)))
                {
                    if (!p.Recipients.Any(x => string.Equals(x, email.Trim(), StringComparison.OrdinalIgnoreCase)))
                        p.Recipients.Add(email.Trim());
                }
            }

            JObject archive = result.Raw != null ? result.Raw["archive"] as JObject : null;
            if (archive != null)
            {
                p.Archived = archive.Value<bool?>("ok") == true;
                p.ArchiveNote = p.Archived == true ? SwimLang.T("✓ Καταχωρίστηκε στο KOE App («Αρχεία Αθλητών/τριων»).") :
                    "⚠ " + SwimLang.T("Όχι στο KOE App: ") + (archive.Value<string>("message") ?? "");
            }

            if (job != null && job.Form != null && !job.Form.IsDisposed)
            {
                job.Form.PdfChanged();

                // (2.25.0) A package in the background keeps the line of the KOE App with its race at once (its window may not open again).
                if (retired && p.VideoReady && race.PackageInfo != null && string.Equals(race.PackageBase, p.BaseName, StringComparison.Ordinal))
                {
                    race.PackageInfo.Archived = p.Archived;
                    race.PackageInfo.ArchiveNote = p.ArchiveNote;
                    MarkDirty();
                }
            }
            else
            {
                // (2.24.3) The window closed before the PDF: the line of the KOE App kept with the package, the coaches' emails in its
                // message file (the window of the ready package has them).
                if (race.PackageInfo != null && string.Equals(race.PackageBase, p.BaseName, StringComparison.Ordinal))
                {
                    race.PackageInfo.Archived = p.Archived;
                    race.PackageInfo.ArchiveNote = p.ArchiveNote;
                    MarkDirty();
                }

                if (p.VideoReady && p.Recipients.Count > 0)
                {
                    try
                    {
                        p.WriteMessage();
                    }
                    catch (Exception e)
                    {
                        log.Error("Could not write the message of the package.", e);
                    }
                }

                if (p.PdfReady)
                    Status(string.Format(SwimLang.T("📦 Το PDF της αποστολής μπήκε στον φάκελό της: «{0}»."), p.PdfPath), false);
            }

            // (2.25.0) A package in the background: the box shows its PDF; the analysis lets go when nothing else waits.
            if (retired && retiredPackage != null && retiredPackage.Package == p)
            {
                FinishIfDone(retiredPackage);
                FormSwimPackageTray.UpdateFor(retiredPackage.Owner);
            }

            return true;
        }

        /// <summary>The PDF in the folder of the package (in place of the one before; another name when that one is open in a program).</summary>
        private static void WritePackagePdf(SwimPackage p, byte[] bytes)
        {
            if (bytes == null || bytes.Length < 5 || bytes[0] != '%' || bytes[1] != 'P' || bytes[2] != 'D' || bytes[3] != 'F')
                throw new InvalidDataException(SwimLang.T("η απάντηση δεν είναι PDF"));

            string temp = p.PdfPath + ".part";
            File.WriteAllBytes(temp, bytes);
            string target = ReplaceFile(temp, p.PdfPath);
            p.PdfPath = target;
            p.PdfReady = true;
        }

        /// <summary>(2.12.0) The short analysis in its own file in the folder of the package (as WritePackagePdf).</summary>
        private static void WritePackagePdfShort(SwimPackage p, byte[] bytes)
        {
            if (bytes == null || bytes.Length < 5 || bytes[0] != '%' || bytes[1] != 'P' || bytes[2] != 'D' || bytes[3] != 'F')
                throw new InvalidDataException(SwimLang.T("η απάντηση δεν είναι PDF"));

            string temp = p.PdfShortPath + ".part";
            File.WriteAllBytes(temp, bytes);
            p.PdfShortPath = ReplaceFile(temp, p.PdfShortPath);
            p.PdfShortReady = true;
        }

        /// <summary>(2.12.0) The url of the short analysis in its own file (the answer of the Apps Script: pdfShort.url), null when none.</summary>
        private static string PdfShortUrl(SwimSheetResult result)
        {
            JObject pdf = result != null && result.Raw != null ? result.Raw["pdfShort"] as JObject : null;
            return pdf != null ? pdf.Value<string>("url") : null;
        }

        /// <summary>A file made (temp) in place of its target; when the target is open in a program, a free name next to it. Returns where.</summary>
        private static string ReplaceFile(string temp, string target)
        {
            for (int i = 1; i < 20; i++)
            {
                string path = i == 1 ? target : Path.Combine(Path.GetDirectoryName(target),
                    Path.GetFileNameWithoutExtension(target) + " (" + i.ToString(CultureInfo.InvariantCulture) + ")" + Path.GetExtension(target));
                try
                {
                    if (File.Exists(path))
                        File.Delete(path);
                    File.Move(temp, path);
                    return path;
                }
                catch (IOException)
                {
                    // Open in a program (a player, a PDF reader): the next name.
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            throw new IOException(SwimLang.T("Το αρχείο είναι ανοιχτό σε άλλο πρόγραμμα: ") + Path.GetFileName(target));
        }

        /// <summary>An error of the sending of a race whose package waits for its PDF: the window says it, the PDF can be asked again.</summary>
        private void PackageSyncFailed(SwimSyncEventArgs e)
        {
            PackageJob job = packageJob;
            if (job == null || e == null || e.RaceId != job.RaceId || !job.Package.PdfWaiting)
                return;
            if (e.State != SwimSyncState.Error && e.State != SwimSyncState.Offline)
                return;

            job.Package.PdfError = string.IsNullOrEmpty(e.Message) ? SwimLang.T("Το PDF δεν έγινε.") : e.Message;
            if (job.Package.SlidesWaiting && !job.Package.SlidesShooting)
            {
                // (2.39.0) No slides without the pages (they come with the PDF asked again).
                job.Package.SlidesWaiting = false;
                job.Package.SlidesNote = SwimLang.T("Χωρίς διαφάνειες: το PDF δεν έγινε.");
            }

            if (job.Form != null && !job.Form.IsDisposed)
                job.Form.PdfChanged();
        }

        /// <summary>
        /// The part of the video of the package: a race from 3 s before the signal to 4 s after the finish (or the last mark); a technique
        /// analysis from 2 s before its first mark to 2 s after its last; else the working zone. Always inside the working zone.
        /// </summary>
        private void PackageRange(out long from, out long to)
        {
            SwimRace race = Race;
            VideoSection zone = frameServer.VideoReader.WorkingZone;
            long a = zone.Start, b = zone.End;
            List<long> marks = race.Marks.Select(m => m.Timestamp).ToList();
            if (!race.IsTraining && race.StartTimestamp.HasValue)
            {
                a = race.StartTimestamp.Value - RealSpan(PackageBefore);
                SwimMark finish = race.GetSplit(race.Distance);
                if (finish != null)
                    b = finish.Timestamp + RealSpan(PackageAfter);
                else if (marks.Count > 0)
                    b = Math.Max(marks.Max(), race.StartTimestamp.Value) + RealSpan(PackageAfter);
            }
            else if (marks.Count > 0)
            {
                a = marks.Min() - RealSpan(PackageTechMargin);
                b = marks.Max() + RealSpan(PackageTechMargin);
            }

            from = Math.Max(zone.Start, Math.Min(a, zone.End));
            to = Math.Min(zone.End, Math.Max(b, from));
        }

        /// <summary>The moments of the pictures of the preview: the start, the 15, the walls (a few) and the finish; else evenly.</summary>
        private List<KeyValuePair<long, string>> PackageMoments(SwimRace race, long from, long to)
        {
            List<KeyValuePair<long, string>> list = new List<KeyValuePair<long, string>>();
            string unit = race.IsYards ? "yd" : SwimLang.T("μ.");
            if (!race.IsTraining && race.StartTimestamp.HasValue)
            {
                list.Add(new KeyValuePair<long, string>(race.StartTimestamp.Value + RealSpan(0.8), SwimLang.T("Εκκίνηση")));
                SwimMark m15 = race.GetSplit(15);
                if (m15 != null)
                    list.Add(new KeyValuePair<long, string>(m15.Timestamp, race.DLabel(15) + unit));
                List<SwimMark> walls = new List<SwimMark>();
                for (int d = race.Pool; d < race.Distance; d += race.Pool)
                {
                    SwimMark w = race.GetSplit(d);
                    if (w != null)
                        walls.Add(w);
                }

                int keep = PackageThumbs - 3;
                for (int i = 0; i < walls.Count && keep > 0; i++)
                {
                    // At most a few walls, spread over the race.
                    if (walls.Count > keep && (i * keep) / walls.Count == ((i - 1) * keep) / walls.Count && i > 0)
                        continue;
                    list.Add(new KeyValuePair<long, string>(walls[i].Timestamp, walls[i].Distance.ToString(CultureInfo.InvariantCulture) + unit));
                }

                SwimMark finish = race.GetSplit(race.Distance);
                if (finish != null)
                    list.Add(new KeyValuePair<long, string>(finish.Timestamp, SwimLang.T("Τερματισμός")));
            }

            if (list.Count < 3)
            {
                list.Clear();
                double tsPerSecond = Math.Max(1e-9, frameServer.VideoReader.Info.AverageTimeStampsPerSeconds);
                for (int i = 0; i < 6; i++)
                {
                    long t = from + (long)Math.Round((to - from) * (i + 0.5) / 6.0);
                    TimeSpan at = TimeSpan.FromSeconds((t - from) / tsPerSecond);
                    list.Add(new KeyValuePair<long, string>(t, string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", (int)at.TotalMinutes, at.Seconds)));
                }
            }

            return list.Where(kv => kv.Key >= from && kv.Key <= to).OrderBy(kv => kv.Key).ToList();
        }

        /// <summary>
        /// The video of the package (on the thread of the window's worker): each frame of the part with the graphics of the analysis (as
        /// the video export draws it), at most 1280 wide, given to ffmpeg; the sound of the video when it has one (not for a video in
        /// slow motion). The pictures of the preview at the moments. Returns the error, null when done (or stopped: the window knows).
        /// </summary>
        private string RenderPackageVideo(SwimPackage package, long from, long to, List<KeyValuePair<long, string>> moments, BackgroundWorker worker)
        {
            string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
            VideoReader reader = frameServer.VideoReader;
            double tsPerSecond = reader.Info.AverageTimeStampsPerSeconds;
            double tsPerFrame = reader.Info.AverageTimeStampsPerFrame;
            double fps = tsPerSecond > 0 && tsPerFrame > 0 ? tsPerSecond / tsPerFrame : 1000.0 / Math.Max(1e-6, Timing.FrameIntervalMilliseconds);
            double hsf = Timing.HighSpeedFactor <= 0 ? 1.0 : Timing.HighSpeedFactor;
            worker.ReportProgress(0, SwimLang.T("Το βίντεο γίνεται με τα γραφικά…"));
            bool sound = Math.Abs(hsf - 1) < 0.01 && tsPerSecond > 0 && SwimVideoEncoder.HasSound(ffmpeg, videoPath);
            int total = (int)Math.Max(1, Math.Round((to - from) / Math.Max(1.0, tsPerFrame))) + 1;
            string temp = package.VideoPath + ".part";
            Size size = Size.Empty;
            byte[] buffer = null;
            Bitmap flushed = null;
            int count = 0, moment = 0;
            DateTime began = DateTime.Now;
            // (2.25.0) The screen does not move its reader while its frames are read here (ReaderInUse); if it was moved all the same, the
            // video goes on from the frame after the last one written (none twice, none missing).
            Kinovea.Video.VideoReader[] readersRead = new[] { reader };
            long last = long.MinValue;
            int jumps = 0;
            using (SwimVideoEncoder encoder = new SwimVideoEncoder())
            {
                try
                {
                    TakeReaders(readersRead);
                    reader.BeforeFrameEnumeration();
                    long current = reader.Current != null ? reader.Current.Timestamp : from;
                    bool hasMore = reader.MoveTo(current, from);
                    bool started = false;
                    while (true)
                    {
                        if (worker.CancellationPending)
                        {
                            encoder.Abort();
                            return null;
                        }

                        VideoFrame frame = reader.Current;
                        if (frame == null || frame.Image == null || frame.Timestamp > to)
                            break;

                        if (started && frame.Timestamp < last)
                        {
                            log.WarnFormat("Swim package video: the reader was at {0} after {1}; back to the frame after {1}.", frame.Timestamp, last);
                            reader.MoveTo(frame.Timestamp, last);
                            if (++jumps > 50 || reader.Current == null || reader.Current.Timestamp != last)
                            {
                                encoder.Abort();
                                return SwimLang.T("Τα καρέ του βίντεο δεν διαβάστηκαν με τη σειρά τους. Ξανά «Νέα δημιουργία».");
                            }

                            hasMore = reader.MoveNext(0, true);
                            if (!hasMore && (reader.Current == null || reader.Current.Timestamp <= last))
                                break;
                            continue;
                        }

                        last = frame.Timestamp;
                        if (!started)
                        {
                            size = SwimPackage.VideoSizeFor(frame.Image.Size);
                            buffer = new byte[size.Width * size.Height * 3];
                            double soundFrom = (frame.Timestamp - reader.Info.FirstTimeStamp) / Math.Max(1e-9, tsPerSecond);
                            double soundSeconds = (to - frame.Timestamp) / Math.Max(1e-9, tsPerSecond) + 2.0 / fps;
                            string error;
                            if (!encoder.Start(ffmpeg, temp, size.Width, size.Height, fps, sound ? videoPath : null, soundFrom, soundSeconds, out error))
                                return error;
                            package.VideoSize = size;
                            package.VideoHasSound = sound;
                            started = true;
                        }

                        if (flushed == null || flushed.Width != frame.Image.Width || flushed.Height != frame.Image.Height)
                        {
                            if (flushed != null)
                                flushed.Dispose();
                            flushed = new Bitmap(frame.Image.Width, frame.Image.Height, PixelFormat.Format24bppRgb);
                        }

                        player.GetFlushedImage(frame, flushed);
                        using (OpenCvSharp.Mat bgr = SwimStrokeVideo.ToWorking(flushed, size.Width, size.Height))
                        {
                            CopyBgr(bgr, buffer, size);
                            TakeCover(package, frame.Timestamp, buffer, size);
                            if (moment < moments.Count && frame.Timestamp >= moments[moment].Key)
                            {
                                string label = moments[moment].Value;
                                while (moment < moments.Count && frame.Timestamp >= moments[moment].Key)
                                    moment++;
                                SwimPackageThumb thumb = new SwimPackageThumb { Label = label, Timestamp = frame.Timestamp, Image = Thumb(bgr, size), Seconds = count / fps };
                                package.Thumbs.Add(thumb);
                                worker.ReportProgress(Percent(count, total), thumb);
                            }
                        }

                        if (!encoder.Write(buffer))
                        {
                            // ffmpeg stopped taking images: a video it finished well is kept (the images to here), else its error.
                            string stopped;
                            if (!encoder.Finish(60000, out stopped))
                                return string.Format(SwimLang.T("Το ffmpeg σταμάτησε: {0}"), string.IsNullOrEmpty(stopped) ? encoder.Errors : stopped);
                            log.WarnFormat("Swim package video: ffmpeg ended after {0} of {1} frames.", count, total);
                            package.VideoPath = ReplaceFile(temp, package.VideoPath);
                            package.VideoSeconds = count / fps;
                            package.VideoReady = true;
                            return null;
                        }

                        count++;
                        if (count % 5 == 0)
                        {
                            double seconds = (DateTime.Now - began).TotalSeconds;
                            double left = count > 0 ? seconds * (total - count) / count : 0;
                            worker.ReportProgress(Percent(count, total), string.Format(CultureInfo.InvariantCulture,
                                SwimLang.T("Το βίντεο γίνεται με τα γραφικά: καρέ {0}/{1} · απομένουν ~{2} δλ."), count, total, Math.Max(0, (int)Math.Round(left))));
                        }

                        if (!hasMore)
                            break;
                        hasMore = reader.MoveNext(0, true);
                    }

                    if (!started)
                        return SwimLang.T("Δεν διαβάστηκε κανένα καρέ του βίντεο.");

                    // (2.39.0) The slides of the race at the end of its video.
                    bool slidesTaken, slidesCancelled;
                    count += AppendSlides(encoder, package, size, fps, worker, out slidesTaken, out slidesCancelled);
                    if (slidesCancelled)
                    {
                        encoder.Abort();
                        return null;
                    }

                    if (!slidesTaken)
                    {
                        string stopped;
                        if (!encoder.Finish(60000, out stopped))
                            return string.Format(SwimLang.T("Το ffmpeg σταμάτησε: {0}"), string.IsNullOrEmpty(stopped) ? encoder.Errors : stopped);
                        log.WarnFormat("Swim package video: ffmpeg ended in the slides, after {0} frames.", count);
                        package.VideoPath = ReplaceFile(temp, package.VideoPath);
                        package.VideoSeconds = count / fps;
                        package.VideoReady = true;
                        return null;
                    }

                    worker.ReportProgress(99, SwimLang.T("Το βίντεο κλείνει…"));
                    string finishError;
                    if (!encoder.Finish(300000, out finishError))
                        return finishError;

                    package.VideoPath = ReplaceFile(temp, package.VideoPath);
                    package.VideoSeconds = count / fps;
                    package.VideoReady = true;
                    log.InfoFormat("Swim package video: {0} frames in {1:0.0} s ({2}x{3}, sound {4}).", count, (DateTime.Now - began).TotalSeconds, size.Width, size.Height, sound);
                    return null;
                }
                catch (Exception e)
                {
                    log.Error("The video of the package failed.", e);
                    encoder.Abort();
                    return e.Message;
                }
                finally
                {
                    GiveReaders(readersRead);
                    if (flushed != null)
                        flushed.Dispose();
                }
            }
        }

        /// <summary>
        /// (2.16.4) The video of the package with a group of screens (on the thread of the window's worker): the video of all the screens of the
        /// group together (RenderGroupFrames: joined in the shape of their videos, at most 1920 x 1080, the graphics always, where the group
        /// shows them), with the sound of the video of the analysis (not for a video in slow motion) and the pictures of the preview at the
        /// moments. Returns the error, null when done (or stopped: the window knows).
        /// </summary>
        private string RenderPackageGroupVideo(SwimPackage package, List<PlayerScreenUserInterface> screens, long from, long to,
            List<KeyValuePair<long, string>> moments, BackgroundWorker worker)
        {
            string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
            double tsPerSecond = frameServer.VideoReader.Info.AverageTimeStampsPerSeconds;
            double hsf = Timing.HighSpeedFactor <= 0 ? 1.0 : Timing.HighSpeedFactor;
            worker.ReportProgress(0, SwimLang.T("Το βίντεο όλων των οθονών γίνεται με τα γραφικά…"));
            bool sound = Math.Abs(hsf - 1) < 0.01 && tsPerSecond > 0 && SwimVideoEncoder.HasSound(ffmpeg, videoPath);
            GroupVideoJob job = new GroupVideoJob
            {
                Graphics = true,
                Sound = sound ? videoPath : null,
                Package = package,
                Moments = moments,
                Progress = SwimLang.T("Το βίντεο όλων των οθονών γίνεται με τα γραφικά: καρέ {0}/{1} · απομένουν ~{2} δλ.")
            };
            string temp = package.VideoPath + ".part";
            string error = RenderGroupFrames(screens, temp, from, to, worker, job);
            if (job.Cancelled)
                return null;
            if (error != null)
                return error;

            package.VideoPath = ReplaceFile(temp, package.VideoPath);
            package.VideoSize = job.Size;
            package.VideoHasSound = sound;
            package.VideoScreens = screens.Count;
            package.VideoSeconds = job.Frames / Math.Max(1e-6, job.Fps);
            package.VideoReady = true;
            log.InfoFormat("Swim package video of a group: {0} screens, {1} frames ({2}x{3}, sound {4}).", screens.Count, job.Frames, job.Size.Width, job.Size.Height, sound);
            return null;
        }

        private static int Percent(int count, int total)
        {
            return Math.Max(0, Math.Min(98, (int)(100.0 * count / Math.Max(1, total))));
        }

        /// <summary>The rows of an image (8-bit BGR) without their padding.</summary>
        private static void CopyBgr(OpenCvSharp.Mat bgr, byte[] buffer, Size size)
        {
            int row = size.Width * 3;
            if (bgr.IsContinuous() && (long)bgr.Step() == row)
            {
                Marshal.Copy(bgr.Data, buffer, 0, row * size.Height);
                return;
            }

            for (int y = 0; y < size.Height; y++)
                Marshal.Copy(bgr.Ptr(y), buffer, y * row, row);
        }

        /// <summary>
        /// (2.39.0) How long the end of the video of a package waits for its slides (they are made with its PDF). (2.39.1) As long as its
        /// PDF and its slides are on the way, at most 10 minutes: the first PDF of a race sends its graphics to the Drive first, then
        /// the sheet makes it, then Edge prints it (the first package with slides missed them after 2 minutes).
        /// </summary>
        private const double SlidesWaitSeconds = 600;

        /// <summary>
        /// (2.39.0) The moment of the picture of the cover of the posts: the entry of the start (else 1 s after the signal); none without
        /// a start.
        /// </summary>
        private long CoverMoment(SwimRace race)
        {
            // (2.53.0) A technique analysis: the entry of its best start, else the push-off of its best turn.
            if (race != null && race.IsTraining)
                return TechCoverMoment();
            if (race == null || !race.StartTimestamp.HasValue)
                return long.MinValue;
            SwimTechPhase start = TechPhases != null ? TechPhases.FirstOrDefault(p => p.Kind == SwimPhaseKind.Start) : null;
            double entry = start != null && start.Entry.HasValue && start.Entry.Value > 0.2 && start.Entry.Value < 3 ? start.Entry.Value : 1.0;
            return race.StartTimestamp.Value + RealSpan(entry);
        }

        /// <summary>
        /// (2.53.0) The moment of the picture of the cover of a technique analysis: the entry of its best start (the start of the panel of
        /// the PDF, BestPhase; 1 s after the signal without it), else the push-off of its best turn (0.3 s after the touch without it); none
        /// without a start or a turn.
        /// </summary>
        private long TechCoverMoment()
        {
            SwimTechPhase start = BestPhase(SwimPhaseKind.Start);
            if (start != null)
            {
                double entry = start.Entry.HasValue && start.Entry.Value > 0.2 && start.Entry.Value < 3 ? start.Entry.Value : 1.0;
                return start.Origin + RealSpan(entry);
            }

            SwimTechPhase turn = BestPhase(SwimPhaseKind.Turn);
            if (turn != null)
            {
                double push = turn.Pushoff.HasValue && turn.Pushoff.Value > 0 && turn.Pushoff.Value < 2 ? turn.Pushoff.Value : 0.3;
                return turn.Origin + RealSpan(push);
            }

            return long.MinValue;
        }

        /// <summary>(2.53.0) The slides of a technique analysis for its package: a training video, with a browser to make them pictures.</summary>
        private static bool WantsTechSlides(SwimRace race)
        {
            // (2.54.0) A video of swims of 25 m: its slides come with its pages (WantsV2).
            return race != null && race.IsTraining && !race.IsSwimTest && SwimPdfPrinter.BrowserPath != null;
        }

        /// <summary>
        /// (2.53.0) The slides of a technique analysis that came with the PDF of its sheet (the Apps Script 2.39.0: techSlides, the frames
        /// of its snapshots asked as {{SNAP:id}}): made pictures on a background thread (ShootSlides: the slides for the end of the video,
        /// the posts in the folder «Instagram»); why there are none when they did not come (an error of the Apps Script, an older one).
        /// </summary>
        private void TechSlidesOf(SwimRace race, SwimPackage p, JObject raw)
        {
            JObject slides = raw != null ? raw["techSlides"] as JObject : null;
            string html = slides != null ? slides.Value<string>("html") : null;
            if (!string.IsNullOrEmpty(html))
            {
                html = WithSnapshots(race, html);
                p.SlidesShooting = true;
                SynchronizationContext ui = SynchronizationContext.Current ?? new SynchronizationContext();
                Task.Factory.StartNew(() => ShootSlides(p, html, ui));
                return;
            }

            string error = raw != null ? raw.Value<string>("techSlidesError") : null;
            p.SlidesWaiting = false;
            if (!string.IsNullOrEmpty(error))
            {
                log.Warn("The web app did not make the slides of the technique analysis: " + error);
                p.SlidesNote = string.Format(SwimLang.T("Οι διαφάνειες δεν έγιναν στο Apps Script ({0}): το βίντεο χωρίς αυτές."), error);
            }
            else
            {
                p.SlidesNote = SwimLang.T("Χωρίς διαφάνειες της τεχνικής: θέλουν το Apps Script 2.39.0 στο KOE App (δες τον οδηγό, «Ενημέρωση του script»).");
            }
        }

        /// <summary>(2.39.0) The picture of the cover of the posts, from the first image of the video at its moment (24-bit BGR rows).</summary>
        private static void TakeCover(SwimPackage package, long timestamp, byte[] bgr, Size size)
        {
            if (package == null || package.CoverJpeg != null || package.CoverTimestamp == long.MinValue || timestamp < package.CoverTimestamp)
                return;
            try
            {
                package.CoverJpeg = SwimSlides.Jpeg(bgr, size);
            }
            catch (Exception e)
            {
                log.Warn("The picture of the cover of the slides was not taken: " + e.Message);
                package.CoverTimestamp = long.MinValue;
            }
        }

        /// <summary>
        /// (2.39.0) The slides of the race at the end of the video of its package (SwimSlides.Write: 3 s each; 2.50.0: the seconds a slide
        /// asks for, «Ο αγώνας με μια ματιά» 8 s), after waiting for them a
        /// while when they are being made (with the PDF). Returns the frames written; taken false when ffmpeg stopped taking images,
        /// cancelled when the analyst stopped the package.
        /// </summary>
        private int AppendSlides(SwimVideoEncoder encoder, SwimPackage package, Size size, double fps, BackgroundWorker worker, out bool taken, out bool cancelled)
        {
            taken = true;
            cancelled = false;
            if (package == null || !package.SlidesWanted)
                return 0;

            Stopwatch wait = Stopwatch.StartNew();
            while (package.SlidesWaiting && wait.Elapsed.TotalSeconds < SlidesWaitSeconds)
            {
                if (worker.CancellationPending)
                {
                    cancelled = true;
                    return 0;
                }

                // (2.39.1) The step they are at, so that a long wait does not look stuck.
                string waited = SlidesWaited(wait.Elapsed);
                // (2.53.0) The slides of a technique analysis: «της ανάλυσης».
                worker.ReportProgress(99, package.SlidesShooting
                    ? string.Format(CultureInfo.InvariantCulture, package.Technique ? SwimLang.T("Φτιάχνονται οι διαφάνειες της ανάλυσης… {0}") : SwimLang.T("Φτιάχνονται οι διαφάνειες του αγώνα… {0}"), waited)
                    : package.PdfWaiting
                        ? string.Format(CultureInfo.InvariantCulture, SwimLang.T("Οι διαφάνειες έρχονται με το PDF του φύλλου… {0}"), waited)
                        : string.Format(CultureInfo.InvariantCulture, package.Technique ? SwimLang.T("Οι διαφάνειες της ανάλυσης ετοιμάζονται… {0} δλ.") : SwimLang.T("Οι διαφάνειες του αγώνα ετοιμάζονται… {0} δλ."), (int)wait.Elapsed.TotalSeconds));
                Thread.Sleep(500);
            }

            List<byte[]> slides;
            List<double> seconds;
            lock (package.Slides)
            {
                slides = package.Slides.ToList();
                seconds = package.SlideSeconds.ToList();
            }
            if (slides.Count == 0)
            {
                if (package.SlidesWaiting)
                {
                    log.Warn("The slides of the package did not come in time: the video without them.");
                    package.SlidesNote = SwimLang.T("Οι διαφάνειες δεν ήρθαν εγκαίρως: το βίντεο χωρίς αυτές («Νέα δημιουργία» για να μπουν).");
                }

                return 0;
            }

            int shown = 0;
            int frames = SwimSlides.Write(encoder, slides, seconds, size, fps, () => worker.CancellationPending,
                (done, all) =>
                {
                    shown = done;
                    worker.ReportProgress(99, string.Format(CultureInfo.InvariantCulture, SwimLang.T("Οι διαφάνειες μπαίνουν στο τέλος του βίντεο: {0}/{1}"), done, all));
                },
                out taken, out cancelled);
            package.VideoSlides = shown;
            package.VideoSlidesSeconds = frames / Math.Max(1, fps);
            log.InfoFormat(CultureInfo.InvariantCulture, "Swim package video: {0} slides at the end ({1} frames, {2:0.0} s).", package.VideoSlides, frames, package.VideoSlidesSeconds);
            return frames;
        }

        /// <summary>(2.39.1) A wait as the window shows it: "45 δλ.", "2:05".</summary>
        internal static string SlidesWaited(TimeSpan elapsed)
        {
            int seconds = (int)Math.Max(0, elapsed.TotalSeconds);
            return seconds < 60 ? seconds.ToString(CultureInfo.InvariantCulture) + SwimLang.T(" δλ.")
                : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", seconds / 60, seconds % 60);
        }

        /// <summary>
        /// (2.39.0) The slides of a race for its package (on a background thread, after its PDF is printed): the picture of the cover from
        /// the video (a while for it), the pictures from the Edge of the computer, the slides of the video kept for its end and the posts
        /// written in the folder «Instagram» of the package; the window told on its thread.
        /// </summary>
        private void ShootSlides(SwimPackage p, string html, SynchronizationContext ui)
        {
            try
            {
                Stopwatch wait = Stopwatch.StartNew();
                while (p.CoverJpeg == null && p.CoverTimestamp != long.MinValue && !p.VideoReady && wait.Elapsed.TotalSeconds < 45)
                    Thread.Sleep(250);

                SwimPdfPrinter.ShotResult shot = SwimPdfPrinter.Shoot(SwimSlides.WithImages(html, SwimSlides.Logo(), p.CoverJpeg));
                if (!shot.Ok)
                {
                    log.Warn("The slides of the package were not made: " + shot.Error);
                    p.SlidesNote = string.Format(SwimLang.T("Οι διαφάνειες δεν έγιναν ({0}): το βίντεο χωρίς αυτές."), shot.Error);
                    return;
                }

                List<SwimPdfPrinter.Shot> videoShots = shot.Shots.Where(x => x.Kind == "v").ToList();
                List<byte[]> video = videoShots.Select(x => x.Png).ToList();
                List<double> seconds = videoShots.Select(x => x.Seconds).ToList();
                List<byte[]> social = shot.Shots.Where(x => x.Kind == "s").Select(x => x.Png).ToList();
                List<string> written = new List<string>();
                try
                {
                    written = WriteSocial(p, social);
                }
                catch (Exception e)
                {
                    log.Error("The posts of the package were not written.", e);
                    p.SlidesNote = SwimLang.T("Οι εικόνες για τα social δεν γράφτηκαν στον φάκελο: ") + e.Message;
                }

                lock (p.Slides)
                {
                    p.Slides.Clear();
                    p.Slides.AddRange(video);
                    p.SlideSeconds.Clear();
                    p.SlideSeconds.AddRange(seconds);
                }

                p.SocialPaths = written;
                log.InfoFormat(CultureInfo.InvariantCulture, "The slides of the package: {0} for the video, {1} posts, in {2:0.0} s (the cover {3}).",
                    video.Count, written.Count, shot.Seconds, p.CoverJpeg != null ? "from the video" : "without a picture");
            }
            catch (Exception e)
            {
                log.Error("The slides of the package failed.", e);
                p.SlidesNote = string.Format(SwimLang.T("Οι διαφάνειες δεν έγιναν ({0}): το βίντεο χωρίς αυτές."), e.Message);
            }
            finally
            {
                p.SlidesWaiting = false;
                p.SlidesShooting = false;
                ui.Post(_ => SlidesChanged(p), null);
            }
        }

        /// <summary>(2.39.0) The posts in the folder «Instagram» of the package, in place of those of before (their names are their numbers).</summary>
        private static List<string> WriteSocial(SwimPackage p, List<byte[]> social)
        {
            List<string> written = new List<string>();
            if (social == null || social.Count == 0)
                return written;
            string folder = p.SocialFolder;
            Directory.CreateDirectory(folder);
            foreach (string old in Directory.GetFiles(folder, "Instagram *.png"))
            {
                try
                {
                    File.Delete(old);
                }
                catch (Exception)
                {
                    // Open in a program: its number is written beside it (ReplaceFile).
                }
            }

            for (int i = 0; i < social.Count; i++)
            {
                string target = Path.Combine(folder, SwimSlides.SocialName(i + 1));
                string temp = target + ".part";
                File.WriteAllBytes(temp, social[i]);
                written.Add(ReplaceFile(temp, target));
            }

            return written;
        }

        /// <summary>(2.39.0) The slides made (or not): the window of the package says it (on the thread of the analysis).</summary>
        private void SlidesChanged(SwimPackage p)
        {
            PackageJob job = packageJob;
            if (job != null && job.Package == p && job.Form != null && !job.Form.IsDisposed)
                job.Form.SlidesChanged();
        }

        /// <summary>A picture of the preview (480 wide at most) from an image of the video of the package.</summary>
        private static Bitmap Thumb(OpenCvSharp.Mat bgr, Size size)
        {
            int width = Math.Min(480, size.Width);
            int height = Math.Max(2, (int)Math.Round(width * (double)size.Height / Math.Max(1, size.Width)));
            using (OpenCvSharp.Mat small = new OpenCvSharp.Mat())
            {
                OpenCvSharp.Cv2.Resize(bgr, small, new OpenCvSharp.Size(width, height), 0, 0, OpenCvSharp.InterpolationFlags.Area);
                return OpenCvSharp.Extensions.BitmapConverter.ToBitmap(small);
            }
        }

        /// <summary>(2.11.0) A part of the PDF made or not (the answer of the Apps Script: pdf.short, pdf.notes); null when not said.</summary>
        private static bool? PdfPartMade(SwimSheetResult result, string part)
        {
            JObject pdf = result != null && result.Raw != null ? result.Raw["pdf"] as JObject : null;
            return pdf != null ? pdf.Value<bool?>(part) : null;
        }

        /// <summary>
        /// (2.10.0) The PDF of the report in the KOE App («Αρχεία Αθλητών/τριων», Apps Script 2.10.0): a short line in the status. Athletes
        /// outside the KOE registry (international) are not said; an older script says nothing.
        /// </summary>
        private void ArchiveStatus(SwimRace race, SwimSheetResult result, string took = "")
        {
            JObject archive = result != null && result.Raw != null ? result.Raw["archive"] as JObject : null;

            // (2.24.2) A graphic of the video (the panel) that did not go up: said with the PDF, as a warning.
            string missed = MissedGraphicsNote(race);
            string time = (string.IsNullOrEmpty(took) ? "" : SwimLang.T(" · PDF ") + took) + missed;
            if (archive == null || race == null)
            {
                if (time.Length > 0)
                    Status(SwimLang.T("✓ PDF ") + took + missed, missed.Length > 0);
                return;
            }

            if (archive.Value<bool?>("ok") == true)
            {
                // (2.24.2) The Apps Script 2.18.1 says when the folder of the files of the KOE App refused the PDF (it went in with its
                // link in the Drive): why, and the owner of the folder.
                string note = archive.Value<string>("note");
                Status(SwimLang.T("✓ Το PDF μπήκε στο «Αρχεία Αθλητών/τριων» του KOE App, με τον αριθμό μητρώου του αθλητή.") +
                    (string.IsNullOrEmpty(note) ? "" : " · " + note) + time, missed.Length > 0);
                return;
            }

            string reason = archive.Value<string>("reason") ?? "";
            string id = (race.AthleteId ?? "").Trim();
            bool international = id.StartsWith("WA", StringComparison.OrdinalIgnoreCase) || id.StartsWith("X-", StringComparison.OrdinalIgnoreCase);
            if (reason == "registry" && international)
            {
                if (time.Length > 0)
                    Status(SwimLang.T("✓ PDF ") + took + missed, missed.Length > 0);
                return;
            }
            Status(SwimLang.T("Το PDF δεν μπήκε στο KOE App: ") + (archive.Value<string>("message") ?? reason) + time, true);
        }

        /// <summary>
        /// (2.16.6) How long a PDF took: «σε 18″ (report 9″ · PDF 6″ · KOE App 3″)» with the parts the Apps Script 2.16.6 measured (and
        /// the wait for another request of the sheet when there was one), else the time of the request alone. "" without either.
        /// </summary>
        public static string PdfTimeText(SwimSheetResult r)
        {
            if (r == null)
                return "";
            JObject t = r.Raw != null ? r.Raw["timings"] as JObject : null;
            Func<string, double?> seconds = k =>
            {
                JToken v = t != null ? t[k] : null;
                return v != null && (v.Type == JTokenType.Integer || v.Type == JTokenType.Float) ? (double?)((double)v / 1000.0) : null;
            };
            double total = r.Seconds > 0 ? r.Seconds : (seconds("total") ?? 0);
            if (total <= 0)
                return "";

            string text = string.Format(CultureInfo.InvariantCulture, SwimLang.T("σε {0:0}″"), Math.Max(1, total));
            double? report = seconds("report"), pdf = seconds("pdf"), archive = seconds("archive"), wait = seconds("lock");
            if (report.HasValue && pdf.HasValue && archive.HasValue)
            {
                text += string.Format(CultureInfo.InvariantCulture, SwimLang.T(" (report {0:0}″ · PDF {1:0}″ · KOE App {2:0}″"), report.Value, pdf.Value, archive.Value);
                if (wait.HasValue && wait.Value >= 1)
                    text += string.Format(CultureInfo.InvariantCulture, SwimLang.T(" · αναμονή {0:0}″"), wait.Value);
                text += ")";
            }

            return text;
        }
    }
}
