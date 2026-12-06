#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Kinovea.ScreenManager
{
    public enum SwimSyncState
    {
        NotConfigured,
        Idle,
        Sending,
        Synced,
        Error,
        Offline
    }

    public class SwimSheetResult
    {
        public bool Ok;
        public bool Retry;
        public string Error;
        public string SheetName;
        public string SheetUrl;
        public string PdfUrl;

        /// <summary>The PDF starts with the page "At a glance" (Apps Script 2.8.0), null when the answer does not say.</summary>
        public bool? PdfQuick;
        public string SpreadsheetName;

        /// <summary>Google Drive file of an uploaded image.</summary>
        public string FileId;
        public JObject Raw;

        /// <summary>(2.16.6) Seconds from the start of the request to its answer (the waiting in the queue not counted).</summary>
        public double Seconds;
    }

    public class SwimSyncEventArgs : EventArgs
    {
        public SwimSyncState State;
        public string Message;
        public string RaceId;
        public SwimSheetResult Result;

        /// <summary>(2.38.0) The answer of a PDF printed by Kinovea and sent to be kept ("pdfStore"), not of a state of the race.</summary>
        public bool Store;
    }

    /// <summary>
    /// Sends the race state to the Google Apps Script web app.
    /// Requests are coalesced: while a request is in flight only the latest state is kept and sent next,
    /// so a fast series of key presses produces at most one queued request.
    /// Network work happens on a background thread, events are raised on the UI thread.
    /// </summary>
    public class SwimSheetClient
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private class Request
        {
            public string Url;
            public string Body;
            public string RaceId;
            public bool Pdf;

            /// <summary>
            /// (2.38.0) A PDF printed by Kinovea to be kept ("pdfStore"): never replaced by a newer state of its race nor replacing it (it
            /// does not bring the race to the sheet), kept apart when it has to be sent again.
            /// </summary>
            public bool Store;

            /// <summary>(2.16.6) When it was sent.</summary>
            public DateTime Started;

            /// <summary>(2.38.0) Its place among the requests that wait to be sent again (a PDF to keep apart from the state of its race).</summary>
            public string FailedKey
            {
                get { return Store ? RaceId + "\u0001store" : RaceId; }
            }
        }

        /// <summary>
        /// (2.16.6) A state of this race waits to be sent (a newer one queued while another was in flight, or a failed one to retry): the
        /// answer that just came is not its latest state.
        /// </summary>
        public bool HasWaiting(string raceId)
        {
            return raceId != null && (pending.Any(p => p.RaceId == raceId) || failed.Values.Any(f => f.RaceId == raceId));
        }

        /// <summary>A PDF can take minutes (the Apps Script can run 6 minutes): it is not cut and sent again meanwhile.</summary>
        private const int PdfTimeout = 330000;
        private const int UpdateTimeout = 120000;
        internal const int ImagesTimeout = 180000;

        public event EventHandler<SwimSyncEventArgs> StateChanged;

        public bool Busy
        {
            get { return inFlight; }
        }

        private readonly SynchronizationContext ui;
        private bool inFlight;
        /// <summary>Requests waiting for the one in flight: at most one per race (the newest state of the race).</summary>
        private readonly List<Request> pending = new List<Request>();

        /// <summary>The last state of each race that could not be sent (offline), retried later.</summary>
        private readonly Dictionary<string, Request> failed = new Dictionary<string, Request>();
        private int failures;
        private System.Windows.Forms.Timer retryTimer;

        public SwimSheetClient()
        {
            ui = SynchronizationContext.Current ?? new SynchronizationContext();
            retryTimer = new System.Windows.Forms.Timer();
            retryTimer.Tick += RetryTimer_Tick;

            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch (Exception e)
            {
                log.Error("Could not enable TLS 1.2.", e);
            }
        }

        /// <summary>
        /// Queue an update (or an update followed by a PDF export) of a race.
        /// </summary>
        public void Enqueue(string url, string body, string raceId, bool pdf)
        {
            Request request = new Request { Url = url, Body = body, RaceId = raceId, Pdf = pdf };

            if (inFlight)
            {
                // The newest state of a race replaces its older pending request (a pending PDF stays a PDF);
                // the requests of the other races keep their turn. (2.38.0) A PDF to keep waits for its turn whatever comes.
                int index = pending.FindIndex(p => p.RaceId == raceId && !p.Store);
                if (index >= 0)
                {
                    if (pending[index].Pdf)
                        AsPdf(request);
                    pending[index] = request;
                }
                else
                {
                    pending.Add(request);
                }

                return;
            }

            Start(request);
        }

        /// <summary>
        /// (2.38.0) The PDF of the report printed by Kinovea from the pages of the web app, to be kept where the PDF of the sheet goes
        /// (body: action "pdfStore"). Its answer is the answer of a PDF (StateChanged, with Store); a newer state of the race does not
        /// replace it, a newer PDF of the race to keep does.
        /// </summary>
        public void EnqueueStore(string url, string body, string raceId)
        {
            Request request = new Request { Url = url, Body = body, RaceId = raceId, Pdf = true, Store = true };
            failed.Remove(request.FailedKey);
            if (inFlight)
            {
                int index = pending.FindIndex(p => p.RaceId == raceId && p.Store);
                if (index >= 0)
                    pending[index] = request;
                else
                    pending.Add(request);
                return;
            }

            Start(request);
        }

        /// <summary>
        /// Test the connection. The callback runs on the UI thread.
        /// </summary>
        public void Ping(string url, string token, Action<SwimSheetResult> callback)
        {
            Simple(url, token, "ping", callback);
        }

        /// <summary>
        /// Download the athlete list of the main Google Sheet. The callback runs on the UI thread.
        /// </summary>
        public void GetAthletes(string url, string token, Action<SwimSheetResult> callback)
        {
            Simple(url, token, "athletes", callback);
        }

        /// <summary>
        /// An international athlete in the sheet "Διεθνείς αθλητές" (since 2.7.6): Raw["id"] his unique code (a new one, or his own when he
        /// is there already); Raw["duplicates"] the athletes he may be (same name and country, a year of birth unknown) unless force.
        /// The callback runs on the UI thread.
        /// </summary>
        public void AddAthlete(string url, string token, JObject athlete, bool force, Action<SwimSheetResult> callback)
        {
            JObject o = NewRequest(token, "addAthlete");
            o["athlete"] = athlete;
            o["force"] = force;
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback);
        }

        /// <summary>Another spelling of the name of an athlete (since 2.7.6). The callback runs on the UI thread.</summary>
        public void AddAlias(string url, string token, string id, string alias, Action<SwimSheetResult> callback)
        {
            JObject o = NewRequest(token, "addAlias");
            o["id"] = id;
            o["alias"] = alias;
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback);
        }

        /// <summary>
        /// (2.9.7) The answers of this Kinovea for the shared learning (sheet "Μάθηση Kinovea" of the Apps Script 2.9.7): each one kept
        /// once there (its Id); Raw["stored"], Raw["seq"]. The callback runs on the UI thread.
        /// </summary>
        public void PushLearning(string url, string token, string origin, JArray records, Action<SwimSheetResult> callback)
        {
            JObject o = NewRequest(token, "learningPush");
            o["origin"] = origin;
            o["records"] = records;
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback, LearningTimeout);
        }

        /// <summary>
        /// (2.9.7) The answers of the shared learning after the one numbered 'since' (0: the latest 'max'): Raw["records"], Raw["seq"]
        /// (the number of the last one), Raw["more"]. The callback runs on the UI thread.
        /// </summary>
        public void PullLearning(string url, string token, long since, int max, Action<SwimSheetResult> callback)
        {
            JObject o = NewRequest(token, "learningPull");
            o["since"] = since;
            o["max"] = max;
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback, LearningTimeout);
        }

        /// <summary>
        /// (2.16.5) The answers of the coaches of this Kinovea for the shared learning of the technique evaluation (sheet "Μάθηση τεχνικής"
        /// of the Apps Script 2.16.5), as PushLearning. The callback runs on the UI thread.
        /// </summary>
        public void PushTechLearning(string url, string token, string origin, JArray records, Action<SwimSheetResult> callback)
        {
            JObject o = NewRequest(token, "techLearningPush");
            o["origin"] = origin;
            o["records"] = records;
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback, LearningTimeout);
        }

        /// <summary>(2.16.5) The answers of the shared learning of the technique evaluation after 'since', as PullLearning. The callback runs on the UI thread.</summary>
        public void PullTechLearning(string url, string token, long since, int max, Action<SwimSheetResult> callback)
        {
            JObject o = NewRequest(token, "techLearningPull");
            o["since"] = since;
            o["max"] = max;
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback, LearningTimeout);
        }

        private const int LearningTimeout = 120000;

        /// <summary>
        /// Download the elite references (sheet "Elite αναφορές"). The callback runs on the UI thread.
        /// </summary>
        public void GetReferences(string url, string token, Action<SwimSheetResult> callback)
        {
            Simple(url, token, "references", callback);
        }

        /// <summary>
        /// Add (or replace) a reference in the sheet "Elite αναφορές". The callback runs on the UI thread.
        /// </summary>
        public void SaveReference(string url, string token, SwimReference reference, Action<SwimSheetResult> callback)
        {
            JObject o = new JObject();
            o["app"] = SwimPayload.AppId;
            o["token"] = token;
            o["action"] = "saveReference";
            o["lang"] = SwimLang.Code;
            o["reference"] = reference.ToJson();
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback);
        }

        /// <summary>
        /// Other analyses of the athlete in the same event (for the comparison with a previous race). The callback runs on the UI thread.
        /// </summary>
        public void GetAnalyses(string url, string token, JObject query, Action<SwimSheetResult> callback)
        {
            JObject o = NewRequest(token, "analyses");
            o["query"] = query;
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback);
        }

        /// <summary>
        /// (2.22.0) A technique analysis already in the Google Sheet becomes an elite technique reference (sheet «Elite τεχνική», Apps
        /// Script 2.17.0): it is then chosen as the elite of other technique analyses. The callback runs on the UI thread.
        /// </summary>
        public void SaveTechElite(string url, string token, string raceId, string name, Action<SwimSheetResult> callback)
        {
            JObject o = NewRequest(token, "saveTechElite");
            o["raceId"] = raceId ?? "";
            o["name"] = name ?? "";
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback);
        }

        /// <summary>
        /// Upload several images of a race together (the charts of the PDF report, PNG): Raw["files"] has [{ id, fileId } or { id, error }].
        /// The callback runs on the UI thread.
        /// </summary>
        public void UploadImages(string url, string token, string raceId, IList<KeyValuePair<string, byte[]>> images, Action<SwimSheetResult> callback)
        {
            JObject o = NewRequest(token, "images");
            o["raceId"] = raceId;
            JArray list = new JArray();
            foreach (KeyValuePair<string, byte[]> image in images)
            {
                JObject item = new JObject();
                item["id"] = image.Key;
                item["mime"] = "image/png";
                item["data"] = Convert.ToBase64String(image.Value);
                list.Add(item);
            }

            o["images"] = list;
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback, ImagesTimeout);
        }

        /// <summary>
        /// Upload a snapshot of the technical analysis (JPEG) to the Drive. The callback runs on the UI thread. (2.24.2) timeout: the
        /// milliseconds it may take (the images of the report, ImagesTimeout).
        /// </summary>
        public void UploadSnapshot(string url, string token, string raceId, string snapshotId, byte[] image, Action<SwimSheetResult> callback, string mime = "image/jpeg", int timeout = 60000)
        {
            JObject o = NewRequest(token, "image");
            o["raceId"] = raceId;
            o["snapshotId"] = snapshotId;
            o["mime"] = mime;
            o["data"] = Convert.ToBase64String(image);
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback, timeout);
        }

        /// <summary>
        /// The library of elite frames (sheet "Elite καρέ"). The callback runs on the UI thread.
        /// </summary>
        public void GetEliteFrames(string url, string token, Action<SwimSheetResult> callback)
        {
            Simple(url, token, "eliteFrames", callback);
        }

        /// <summary>
        /// Add a frame to the elite library. The callback runs on the UI thread.
        /// </summary>
        public void SaveEliteFrame(string url, string token, JObject frame, byte[] jpeg, Action<SwimSheetResult> callback)
        {
            JObject o = NewRequest(token, "saveEliteFrame");
            o["frame"] = frame;
            o["mime"] = "image/jpeg";
            o["data"] = Convert.ToBase64String(jpeg);
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback);
        }

        /// <summary>
        /// Download an image of the snapshots or of the elite library (base64 in Raw["data"]). The callback runs on the UI thread.
        /// </summary>
        public void GetImage(string url, string token, string fileId, Action<SwimSheetResult> callback)
        {
            JObject o = NewRequest(token, "getImage");
            o["fileId"] = fileId;
            Send(url, o.ToString(Newtonsoft.Json.Formatting.None), callback);
        }

        private static JObject NewRequest(string token, string action)
        {
            JObject o = new JObject();
            o["app"] = SwimPayload.AppId;
            o["token"] = token;
            o["action"] = action;
            o["lang"] = SwimLang.Code;
            return o;
        }

        private void Simple(string url, string token, string action, Action<SwimSheetResult> callback)
        {
            Send(url, NewRequest(token, action).ToString(Newtonsoft.Json.Formatting.None), callback);
        }

        private void Send(string url, string body, Action<SwimSheetResult> callback, int timeout = 60000)
        {
            Task.Factory.StartNew(() => Post(url, body, timeout)).ContinueWith(t =>
            {
                SwimSheetResult result = t.IsFaulted ? new SwimSheetResult { Ok = false, Error = t.Exception.GetBaseException().Message } : t.Result;
                ui.Post(_ => callback(result), null);
            });
        }

        private void Start(Request request)
        {
            inFlight = true;

            // A newer state of a race that failed replaces its retry (and keeps a PDF that was asked for). (2.38.0) Not a PDF to keep.
            Request old;
            if (request.RaceId != null && !request.Store && failed.TryGetValue(request.RaceId, out old))
            {
                if (old.Pdf)
                    AsPdf(request);
                failed.Remove(request.RaceId);
                if (failed.Count == 0)
                    retryTimer.Stop();
            }

            Raise(SwimSyncState.Sending, request.Store ? SwimLang.T("📄 Το PDF ανεβαίνει στο Drive…") : request.Pdf ? SwimLang.T("Δημιουργία PDF…") : SwimLang.T("Αποστολή…"),
                request.RaceId, null, request.Store);
            request.Started = DateTime.Now;

            Task.Factory.StartNew(() => Post(request.Url, request.Body, request.Pdf ? PdfTimeout : UpdateTimeout)).ContinueWith(t =>
            {
                SwimSheetResult result = t.IsFaulted ? new SwimSheetResult { Ok = false, Retry = true, Error = t.Exception.GetBaseException().Message } : t.Result;
                ui.Post(_ => Completed(request, result), null);
            });
        }

        /// <summary>
        /// A newer state of a race replaces a PDF that was asked for: it is sent as a PDF (its body too, which was built as an update),
        /// with its charts drawn by Kinovea when the Apps Script asks for them.
        /// </summary>
        private static void AsPdf(Request request)
        {
            request.Pdf = true;
            try
            {
                JObject o = JObject.Parse(request.Body);
                if (o.Value<string>("action") == "pdf")
                    return;
                o["action"] = "pdf";
                o["drawCharts"] = true;
                request.Body = o.ToString(Newtonsoft.Json.Formatting.None);
            }
            catch (Exception e)
            {
                log.Error("Could not make a PDF request of an update.", e);
            }
        }

        private void Completed(Request request, SwimSheetResult result)
        {
            inFlight = false;
            if (result != null && request.Started != DateTime.MinValue)
                result.Seconds = (DateTime.Now - request.Started).TotalSeconds;

            if (result.Ok)
            {
                failures = 0;
                string message = SwimLang.T("Συγχρονίστηκε ") + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                Raise(SwimSyncState.Synced, message, request.RaceId, result, request.Store);
            }
            else
            {
                failures++;
                SwimSyncState state = result.Retry ? SwimSyncState.Offline : SwimSyncState.Error;
                Raise(state, result.Error, request.RaceId, result, request.Store);

                if (result.Retry)
                {
                    // (2.38.0) A PDF to keep is sent again itself (a newer state of the race does not bring it).
                    int index = request.Store ? -1 : pending.FindIndex(p => p.RaceId == request.RaceId && !p.Store);
                    if (index >= 0)
                    {
                        // A newer state of the race is waiting: it is sent instead (with the PDF if one was asked for).
                        if (request.Pdf)
                            AsPdf(pending[index]);
                    }
                    else
                    {
                        // Retry later with the same state, unless a newer state arrives first.
                        if (request.RaceId != null)
                            failed[request.FailedKey] = request;
                        int delay = failures <= 1 ? 5000 : (failures <= 3 ? 15000 : 30000);
                        retryTimer.Interval = delay;
                        retryTimer.Start();
                    }
                }
            }

            if (pending.Count == 0 && result.Ok && failed.Count > 0)
            {
                // The connection is back: the states of the other races that failed are sent now.
                MoveFailedToPending();
            }

            if (pending.Count > 0)
            {
                Request next = pending[0];
                pending.RemoveAt(0);
                Start(next);
            }
        }

        private void MoveFailedToPending()
        {
            retryTimer.Stop();
            foreach (Request request in failed.Values)
            {
                if (!pending.Any(p => p.RaceId == request.RaceId && p.Store == request.Store))
                    pending.Add(request);
            }

            failed.Clear();
        }

        private void RetryTimer_Tick(object sender, EventArgs e)
        {
            retryTimer.Stop();
            if (failed.Count == 0)
                return;

            if (inFlight)
            {
                // Busy with another request: try again a little later.
                retryTimer.Start();
                return;
            }

            MoveFailedToPending();
            if (pending.Count > 0)
            {
                Request next = pending[0];
                pending.RemoveAt(0);
                Start(next);
            }
        }

        private void Raise(SwimSyncState state, string message, string raceId, SwimSheetResult result, bool store = false)
        {
            EventHandler<SwimSyncEventArgs> handler = StateChanged;
            if (handler == null)
                return;

            // (2.22.0) What the window does with the state must never stop the sending: an error there (the window being closed while
            // "Sending…" is shown: a tooltip without its window) left the request marked as on its way without ever being sent, and
            // every analysis after it waited behind it until Kinovea was started again.
            try
            {
                handler(this, new SwimSyncEventArgs { State = state, Message = message, RaceId = raceId, Result = result, Store = store });
            }
            catch (Exception e)
            {
                log.Error("The state of the sending could not be shown (" + state + ").", e);
            }
        }

        private static SwimSheetResult Post(string url, string body, int timeout)
        {
            SwimSheetResult result = new SwimSheetResult();
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url.Trim());
                request.Method = "POST";
                request.ContentType = "application/json; charset=utf-8";
                request.AllowAutoRedirect = true;
                request.Timeout = timeout;
                request.ReadWriteTimeout = timeout;
                request.UserAgent = "Kinovea-SwimAnalysis";

                byte[] data = Encoding.UTF8.GetBytes(body);
                request.ContentLength = data.Length;
                using (Stream stream = request.GetRequestStream())
                    stream.Write(data, 0, data.Length);

                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    Parse(reader.ReadToEnd(), result);
                }
            }
            catch (WebException e)
            {
                result.Ok = false;
                HttpWebResponse response = e.Response as HttpWebResponse;
                if (response != null)
                {
                    int code = (int)response.StatusCode;
                    result.Error = string.Format(SwimLang.T("Σφάλμα HTTP {0} από το Google. Έλεγξε τη διεύθυνση της Εφαρμογής Ιστού."), code);
                    result.Retry = code >= 500 || code == 429;
                }
                else
                {
                    result.Error = SwimLang.T("Χωρίς σύνδεση με το Google (") + e.Status + SwimLang.T("). Τα δεδομένα είναι αποθηκευμένα, θα ξαναπροσπαθήσει.");
                    result.Retry = true;
                }
            }
            catch (UriFormatException)
            {
                result.Ok = false;
                result.Error = SwimLang.T("Μη έγκυρη διεύθυνση Εφαρμογής Ιστού.");
            }
            catch (Exception e)
            {
                result.Ok = false;
                result.Error = e.Message;
                result.Retry = true;
            }

            return result;
        }

        private static void Parse(string text, SwimSheetResult result)
        {
            JObject o;
            try
            {
                o = JObject.Parse(text);
            }
            catch (Exception)
            {
                result.Ok = false;
                result.Error = SwimLang.T("Η απάντηση δεν είναι JSON. Έλεγξε ότι η Εφαρμογή Ιστού έχει πρόσβαση \"Οποιοσδήποτε\" και ότι η διεύθυνση τελειώνει σε /exec.");
                return;
            }

            result.Raw = o;
            result.Ok = o.Value<bool?>("ok") ?? false;
            result.Retry = o.Value<bool?>("retry") ?? false;
            result.Error = o.Value<string>("error");
            result.SheetName = o.Value<string>("sheetName");
            result.SheetUrl = o.Value<string>("sheetUrl") ?? o.Value<string>("url");
            result.SpreadsheetName = o.Value<string>("spreadsheet");
            result.FileId = o.Value<string>("fileId");

            JObject pdf = o["pdf"] as JObject;
            if (pdf != null)
            {
                result.PdfUrl = pdf.Value<string>("url");
                result.PdfQuick = pdf.Value<bool?>("quick");
            }
        }
    }

    /// <summary>
    /// Builds the JSON body expected by the Apps Script backend (SwimRaceAnalysis.gs).
    /// All event times are sent in seconds after the start signal; the backend does the analysis.
    /// </summary>
    public static class SwimPayload
    {
        /// <summary>Lets the backend recognize our requests inside a project that has its own doPost.</summary>
        public const string AppId = "kinovea-swim";

        /// <summary>
        /// (2.32.0) In place of a distance no swimmer has: the estimate of the video graphics for the breakout after this wall (from the
        /// times), said as an estimate; nothing when there is none or a value stands.
        /// </summary>
        private static void Estimated(JObject target, SwimReel reel, int wall, string key, double? standing)
        {
            if (standing.HasValue || reel == null || reel.Pool <= 0)
                return;

            int lap = wall / reel.Pool;
            double estimate;
            if (!reel.BreakoutDistances.TryGetValue(lap, out estimate) || reel.BreakoutMeasured.Contains(lap))
                return;

            target[key] = Math.Round(estimate, 1);
            target["underwaterEstimated"] = true;
        }

        public static string Build(SwimRace race, SwimComputed computed, List<SwimTechPhase> tech, SwimTiming timing, long timeOrigin,
            SwimSettings settings, string videoName, string action, SwimFinal finalOfEvent = null, bool drawCharts = false, JObject extra = null)
        {
            JObject r = new JObject();
            r["id"] = race.Id;
            r["kind"] = race.IsTraining ? SwimRace.KindTraining : SwimRace.KindRace;
            // (2.54.0) A training video of swims of 25 m (the technique analysis of swimming): "dive" or "push".
            if (race.IsSwimTest)
                r["swimTest"] = race.SwimTest;
            r["athlete"] = race.Athlete ?? "";
            r["athleteId"] = race.AthleteId ?? "";
            r["gender"] = race.AthleteGender ?? "";
            r["club"] = race.AthleteClub ?? "";
            r["category"] = race.AthleteCategory ?? "";
            r["birthYear"] = race.AthleteBirthYear ?? "";
            r["lane"] = race.Lane > 0 ? race.Lane.ToString(CultureInfo.InvariantCulture) : "";
            r["style"] = race.Style;
            r["relay"] = race.Relay;
            r["distance"] = race.Distance;
            r["distanceLabel"] = race.DistanceLabel;
            r["pool"] = race.Pool;
            r["poolUnit"] = race.IsYards ? SwimRace.UnitYards : SwimRace.UnitMeters;
            // (2.49.0) In a pool in yards the «15» of every length is the 15 m mark (16.4 yd): the Apps Script 2.36.0 measures the
            // distances, the speeds and the stroke rate of the length as Kinovea does (an older one leaves it).
            if (race.IsYards)
                r["mark15"] = Math.Round(SwimRace.MarkOf15, 6);
            r["competition"] = race.Competition ?? "";
            r["location"] = race.Location ?? "";
            r["round"] = race.Round ?? "";
            r["date"] = race.Date ?? "";
            r["video"] = videoName ?? "";
            r["strokeRounding"] = settings.StrokeRounding;

            // The language of the report and the PDF (since 2.7.7; an older script makes them in Greek). The values stay in Greek.
            r["lang"] = SwimLang.Code;

            // (2.42.0) A relay: its swimmers (the analysis of each leg goes to the card of his athlete in the KOE App) and its exchanges
            // (the touch, the feet off the block, their time and the ids of their snapshots: their pictures go into the PDF here).
            if (race.IsRelayOfFour)
            {
                JArray legs = new JArray();
                foreach (SwimRelayLeg l in race.RelayLegs.OrderBy(x => x.Leg))
                {
                    JObject o = new JObject();
                    o["leg"] = l.Leg;
                    o["style"] = race.LegStyle(l.Leg);
                    o["athlete"] = l.Athlete ?? "";
                    o["athleteId"] = l.AthleteId ?? "";
                    o["gender"] = l.AthleteGender ?? "";
                    o["club"] = l.AthleteClub ?? "";
                    o["category"] = l.AthleteCategory ?? "";
                    o["birthYear"] = l.AthleteBirthYear ?? "";
                    o["match"] = l.Match ?? "";
                    if (l.OfficialTime.HasValue)
                        o["official"] = Math.Round(l.OfficialTime.Value, 2);
                    if (l.OfficialExchange.HasValue)
                        o["officialExchange"] = Math.Round(l.OfficialExchange.Value, 2);
                    legs.Add(o);
                }

                r["relayLegs"] = legs;
                JArray exchanges = new JArray();
                foreach (SwimExchange x in SwimRelay.Exchanges(race, computed))
                {
                    JObject o = new JObject();
                    o["n"] = x.Number;
                    o["wall"] = x.Wall;
                    o["touch"] = x.Touch.HasValue ? (JToken)SwimCalculator.Ms(x.Touch.Value) : JValue.CreateNull();
                    o["feetOff"] = x.FeetOff.HasValue ? (JToken)SwimCalculator.Ms(x.FeetOff.Value) : JValue.CreateNull();
                    o["ex"] = x.Time.HasValue ? (JToken)Math.Round(x.Time.Value, 3) : JValue.CreateNull();
                    o["official"] = x.Official.HasValue ? (JToken)Math.Round(x.Official.Value, 2) : JValue.CreateNull();
                    o["touchSnap"] = x.TouchSnapshot ?? "";
                    o["offSnap"] = x.OffSnapshot ?? "";
                    // (2.46.0) The start of the next leg: the entry of his head (E) and its distance from the wall of the exchange.
                    SwimTurnComputed leg = computed.Turns.FirstOrDefault(t => t.Wall == x.Wall);
                    if (leg != null && leg.Entry.HasValue)
                        o["entry"] = SwimCalculator.Ms(leg.Entry.Value);
                    SwimTurnManual legManual = race.GetTurn(x.Wall, false);
                    if (legManual != null && legManual.EntryDist.HasValue)
                        o["entryDist"] = Math.Round(legManual.EntryDist.Value, 2);
                    exchanges.Add(o);
                }

                r["relayExchanges"] = exchanges;
            }

            JArray checkpoints = new JArray();
            if (!race.IsTraining)
            {
                foreach (SwimRow row in computed.Rows)
                {
                    JObject cp = new JObject();
                    cp["d"] = row.D;
                    // (2.22.0) The times in whole milliseconds, never after their frame (SwimCalculator.Ms): the ones the numbers of the
                    // program are computed from, so the report shows the same. (Rounded to the nearest millisecond until now: a time of
                    // the video such as 57.7046 went as 57.705 and the report showed 57.71, the program 57.70.)
                    cp["t"] = row.T.HasValue ? (double?)SwimCalculator.Ms(row.T.Value) : null;
                    // (2.15.0) The mark's time on the video where an official time stands for the checkpoint a little off its frame: the
                    // script times what is timed on the video (strokes, turn, last stroke, kicks) from it, as SwimCalculator (2.9.5b).
                    if (!double.IsNaN(row.OnVideo) && (!row.T.HasValue || Math.Abs(SwimCalculator.Ms(row.OnVideo) - SwimCalculator.Ms(row.T.Value)) > 0.0005))
                        cp["v"] = SwimCalculator.Ms(row.OnVideo);
                    checkpoints.Add(cp);
                }
            }

            r["checkpoints"] = checkpoints;
            r["strokes"] = Times(computed.Strokes);

            // Strokes of the segments typed by the analyst: they have priority over the stroke times. (2.34.0) Also a count he accepted
            // as shown that stands against the marks (a whole stroke more or less now, SwimRow.StrokesChanged); the counts accepted
            // that the marks still give are not sent (the script counts the marks as the program).
            if (!race.IsTraining)
            {
                SortedDictionary<int, double> standing = new SortedDictionary<int, double>();
                if (race.StrokeCounts != null)
                {
                    foreach (KeyValuePair<int, double> pair in race.StrokeCounts)
                        standing[pair.Key] = pair.Value;
                }

                foreach (SwimRow row in computed.Rows)
                {
                    if (row.StrokesChanged && row.Strokes.HasValue && !standing.ContainsKey(row.D))
                        standing[row.D] = row.Strokes.Value;
                }

                JObject counts = new JObject();
                foreach (KeyValuePair<int, double> pair in standing)
                {
                    if (race.GetSplit(pair.Key) != null)
                        counts[pair.Key.ToString(CultureInfo.InvariantCulture)] = pair.Value;
                }

                if (counts.Count > 0)
                    r["segmentStrokes"] = counts;
            }
            r["kicks"] = Times(computed.Kicks);
            r["breakouts"] = Times(computed.Breakouts);
            // The release from the block at the official reaction time when it stands (since 2026-10-19).
            List<double> feetOff = computed.FeetOff.Select(x => SwimCalculator.Ms(x)).ToList();
            if (computed.BlockOfficial && computed.BlockTime.HasValue)
            {
                if (computed.BlockMarkTime.HasValue)
                    feetOff.Remove(computed.BlockMarkTime.Value);
                feetOff.Add(computed.BlockTime.Value);
                feetOff.Sort();
            }

            r["feetOff"] = Times(feetOff);
            // (2.15.0) The release marked on the video when the official reaction time took its place: the flight is from it (the entry is a
            // time of the video), as in SwimCalculator.
            if (computed.BlockOfficial && computed.BlockMarkTime.HasValue)
                r["releaseMark"] = SwimCalculator.Ms(computed.BlockMarkTime.Value);
            r["entries"] = Times(computed.Entries);

            JObject manual = new JObject();
            // The typed (official) reaction time has priority over the one marked on the video.
            double? reaction = race.Reaction ?? (computed.ReactionTime.HasValue ? (double?)Math.Round(computed.ReactionTime.Value, 3) : null);
            manual["reaction"] = reaction;
            // (2.36.0) Not the entry of the hips nor the speeds of the hips and the feet: their fields went (the analyst's request).
            // (2.41.0) The entry of the head (Apps Script 2.27.0 writes «(κεφάλι)» and compares it only with entries of the head); the
            // hands' only in an analysis marked so before 2.41.0, and then nothing of the head (the times of "entries" are the hands').
            bool headEntry = race.HeadEntry();
            manual["entryHead"] = headEntry;
            manual["entryDistHead"] = headEntry ? race.EntryDistHead : null;
            manual["entryVelHead"] = headEntry ? race.EntryVelHead : null;
            manual["entryDistHands"] = headEntry ? null : race.EntryDistHands;
            manual["entryVelHands"] = headEntry ? null : race.EntryVelHands;
            // (2.32.0) A distance no swimmer has is not sent (a measurement with the calibration of another frame of a moving camera); the
            // estimate of the video graphics instead, said as an estimate.
            // Only for an estimate in place of such a distance: the send never fails because of it.
            SwimReel reel = null;
            try
            {
                reel = race.IsTraining ? null : SwimReel.Build(race, computed);
            }
            catch (Exception)
            {
                reel = null;
            }

            bool startUnderwater = SwimReel.PossibleBreakout(race, 0, race.UnderwaterDist);
            bool startBreakout = SwimReel.PossibleBreakout(race, 0, race.BreakoutDist);
            manual["underwaterDist"] = startUnderwater ? race.UnderwaterDist : null;
            // (2.15.0) The start's distance estimated from the times (not measured): the script marks it and takes no speed from it.
            if (startUnderwater && race.UnderwaterEstimated && race.UnderwaterDist.HasValue)
                manual["underwaterEstimated"] = true;
            manual["breakoutDist"] = startBreakout ? race.BreakoutDist : null;
            if (!startUnderwater || !startBreakout)
                Estimated(manual, reel, 0, "underwaterDist", startUnderwater ? race.UnderwaterDist : null);
            manual["finishLastStrokeDist"] = race.FinishLastStrokeDist;

            // (2.34.0) The average speed from the signal to the breakout also when only the distance of the breakout was measured (📍):
            // the script takes it from the distance under the water, which is then missing or an estimate, and the cell stayed
            // empty. Sent only then (the script takes a value of the program before its own); otherwise the script's as before.
            bool measuredUnderwater = startUnderwater && race.UnderwaterDist.HasValue && !race.UnderwaterEstimated;
            if (!race.IsTraining && !measuredUnderwater && startBreakout && race.BreakoutDist.HasValue && race.BreakoutDist.Value > 0 &&
                computed.StartUnderwaterTime.HasValue && computed.StartUnderwaterTime.Value > 0)
                manual["signalBreakoutVel"] = Math.Round(race.BreakoutDist.Value * race.K / computed.StartUnderwaterTime.Value, 3);

            // (2.35.0) The phases of the start as the program measures them (Apps Script 2.20.0: a row of the start of the report):
            // signal → entry, entry → breakout, breakout → 15; m/s (2.41.0: from the head to the head). Only the values, not how.
            SwimTechPhase startPhase = tech == null || race.IsTraining ? null : tech.FirstOrDefault(p => p.Kind == SwimPhaseKind.Start);
            if (startPhase != null)
            {
                double? sigEntry = startPhase.Value("sigEntryVel"), entryBreakout = startPhase.Value("uwVel"), breakout15 = startPhase.Value("bo15Vel");
                if (sigEntry.HasValue)
                    manual["sigEntryVel"] = Math.Round(sigEntry.Value, 3);
                if (entryBreakout.HasValue)
                    manual["entryBreakoutVel"] = Math.Round(entryBreakout.Value, 3);
                if (breakout15.HasValue)
                    manual["breakout15Vel"] = Math.Round(breakout15.Value, 3);
                // (2.42.0) The average speed from the signal to the breakout of the sheet from the breakout of the speeds too (the rule
                // of the breakout), as these three: until 2.41.2 from the distance measured (2.34.0 above, or the script's from the
                // distance under the water), also where the rule took the breakout nearer. The PDF and the video do not show it.
                double? signalBreakout = SwimTechCalculator.SignalBreakoutSpeed(startPhase, race.K);
                if (signalBreakout.HasValue)
                    manual["signalBreakoutVel"] = Math.Round(signalBreakout.Value, 3);
                // (2.41.1) The check of the breakout (Apps Script 2.27.1: ⚠ in the PDF): slower to the 15 than the swimming after it;
                // (2.41.2) only where the rule of the breakout could not take it to the swimming (the marks are off).
                if (breakout15.HasValue && startPhase.SlowAfterBreakout)
                    manual["breakout15Slow"] = true;
            }

            JObject turns = new JObject();
            foreach (var pair in race.Turns)
            {
                JObject t = new JObject();
                bool possible = SwimReel.PossibleBreakout(race, pair.Key, pair.Value.UnderwaterDist);
                t["underwaterDist"] = possible ? pair.Value.UnderwaterDist : null;
                t["turnTime"] = pair.Value.TurnTime;
                if (!possible)
                    Estimated(t, reel, pair.Key, "underwaterDist", null);

                // (2.15.0) The estimate from the times is said (the report does not take a speed from it), and the underwater speed of
                // the turn as the program measures it: (2.35.0, from the head again) (breakout distance − head at the push-off) /
                // (breakout − push-off), m/s; and (Apps Script 2.20.0) from the breakout to the head at +15.
                if (possible && pair.Value.UnderwaterEstimated && pair.Value.UnderwaterDist.HasValue)
                    t["underwaterEstimated"] = true;
                SwimTechPhase turnPhase = tech == null ? null : tech.FirstOrDefault(p => p.Kind == SwimPhaseKind.Turn && p.Wall == pair.Key);
                double? uwSpeed = turnPhase != null ? turnPhase.Value("uwVel") : null;
                if (uwSpeed.HasValue && !race.IsTraining)
                    t["uwSpeed"] = Math.Round(uwSpeed.Value, 3);
                double? bo15Speed = turnPhase != null ? turnPhase.Value("bo15Vel") : null;
                if (bo15Speed.HasValue && !race.IsTraining)
                    t["bo15Speed"] = Math.Round(bo15Speed.Value, 3);
                // (2.41.1) The check of the breakout: slower to the +15 than the swimming after it (Apps Script 2.27.1: ⚠ in the PDF);
                // (2.41.2) only where the rule of the breakout could not take it to the swimming (the marks are off).
                if (bo15Speed.HasValue && !race.IsTraining && turnPhase.SlowAfterBreakout)
                    t["bo15Slow"] = true;
                turns[pair.Key.ToString(CultureInfo.InvariantCulture)] = t;
            }

            manual["turns"] = turns;
            r["manual"] = manual;

            if (computed.Reference != null)
                r["reference"] = computed.Reference.ToJson();

            JObject compare = new JObject();
            compare["pb"] = race.ComparePb ?? "";

            // (2.22.0) A technique analysis: the previous analysis of the athlete and the elite chosen for the report (Apps Script 2.17.0).
            if (race.IsTraining)
            {
                if (!string.IsNullOrEmpty(race.TechPrev))
                    compare["techPrev"] = race.TechPrev;
                if (race.TechElite != null && race.TechElite.IsSet)
                    compare["techElite"] = race.TechElite.ToJson();
            }

            r["compare"] = compare;

            // (2.44.0) The zones of the ΔΑΚ the dial of the video drew with (Apps Script 2.30.0): the PDF shows the same.
            if (race.DakZones != null && !race.IsTraining)
                r["dakZones"] = race.DakZones.ToJson();

            // (2.47.0) And the zones of each leg of a relay (Apps Script 2.33.0): the PDF draws the dial of each swimmer with the same.
            if (race.IsRelayOfFour && race.LegDakZones != null && race.LegDakZones.Count == 4)
                r["legDakZones"] = new JArray(race.LegDakZones.Select(z => z != null ? (JToken)z.ToJson() : JValue.CreateNull()));

            // The final of the event kept on this computer (e.g. the 8 of an Olympic final): the report compares the race with them.
            if (finalOfEvent != null && finalOfEvent.Swimmers.Count >= 2 && !race.IsTraining)
                r["finals"] = Finals(finalOfEvent, SwimFinalsCompare.Metrics(race, computed, finalOfEvent));

            // Frame of the finish with the graphics of the video (once uploaded to the Drive, and while the finish is marked).
            if (race.FinalFrame != null && !string.IsNullOrEmpty(race.FinalFrame.FileId) && race.StartTimestamp.HasValue &&
                race.GetSplit(race.Distance) != null)
            {
                JObject final = new JObject();
                final["fileId"] = race.FinalFrame.FileId;
                final["t"] = SwimCalculator.Ms(timing.Seconds(race.FinalFrame.Timestamp, race.StartTimestamp.Value));
                r["finalFrame"] = final;
            }

            // Graphics of the video for the report (the summary card, the race against the final), once uploaded to the Drive.
            JArray graphics = new JArray();
            foreach (SwimReportGraphic graphic in race.Graphics.Where(x => x != null && !string.IsNullOrEmpty(x.FileId)))
            {
                JObject item = new JObject();
                item["id"] = graphic.Id;
                item["fileId"] = graphic.FileId;
                graphics.Add(item);
            }

            // (2.24.0) Also the panels of the start and the turn of a technique analysis.
            if (graphics.Count > 0)
                r["graphics"] = graphics;

            // The charts of the report drawn by Kinovea (with the current drawing), with the hash of the values they show.
            JArray charts = new JArray();
            foreach (SwimChartImage chart in (race.ChartImages ?? new List<SwimChartImage>()).Where(x => x != null && !string.IsNullOrEmpty(x.FileId) &&
                !string.IsNullOrEmpty(x.Hash) && x.Painter == SwimChartPainter.Version))
            {
                JObject item = new JObject();
                item["id"] = chart.Id;
                item["fileId"] = chart.FileId;
                item["hash"] = chart.Hash;
                charts.Add(item);
            }

            if (charts.Count > 0 && !race.IsTraining)
                r["chartImages"] = charts;
            r["tech"] = Tech(race, tech, timing, timeOrigin);

            JObject body = new JObject();
            body["app"] = AppId;
            body["token"] = settings.Token ?? "";
            body["action"] = action;
            body["lang"] = SwimLang.Code;
            body["race"] = r;
            if (drawCharts && !race.IsTraining)
                body["drawCharts"] = true;

            // (2.11.0) The parts of the PDF (Apps Script 2.11.0): the short analysis, the full one, or both.
            if (!race.IsTraining)
            {
                JObject parts = new JObject();
                parts["short"] = settings.PdfShort;
                parts["full"] = settings.PdfFull || !settings.PdfShort;
                // (2.12.0) Both in two separate files (Apps Script 2.12.0; an older one makes one PDF).
                if (settings.PdfSeparate && settings.PdfShort && settings.PdfFull)
                    parts["separate"] = true;
                body["pdfParts"] = parts;
            }

            // (2.10.0) More for the Apps Script (the package for the coaches: the PDF itself and the coaches' emails in the answer).
            if (extra != null)
            {
                foreach (JProperty p in extra.Properties())
                    body[p.Name] = p.Value.DeepClone();
            }

            return body.ToString(Newtonsoft.Json.Formatting.None);
        }

        /// <summary>
        /// The swimmers of a final, fastest first (rank, name and time at each checkpoint in pool units), and each value of the race
        /// among them as the panel shows it: the athlete, his place, the winner, the mean, the best and the gap to the winner (text).
        /// </summary>
        private static JObject Finals(SwimFinal final, List<SwimFinalsMetric> metrics)
        {
            JObject f = new JObject();
            f["label"] = final.LabelGreek;
            f["source"] = final.Source ?? "";
            JArray swimmers = new JArray();
            foreach (SwimFinalist s in final.Swimmers.OrderBy(x => x.Rank > 0 ? x.Rank : int.MaxValue).Take(8))
            {
                JArray times = new JArray();
                foreach (KeyValuePair<int, double> c in s.Checkpoints)
                {
                    JObject t = new JObject();
                    t["d"] = c.Key;
                    t["t"] = Math.Round(c.Value, 2);
                    times.Add(t);
                }

                JObject o = new JObject();
                o["rank"] = s.Rank;
                o["name"] = s.Name ?? "";
                o["times"] = times;
                swimmers.Add(o);
            }

            f["swimmers"] = swimmers;

            // The swimmer of the final with the best place: the winner.
            int winner = -1;
            for (int i = 0; i < final.Swimmers.Count; i++)
            {
                if (final.Swimmers[i].Rank > 0 && (winner < 0 || final.Swimmers[i].Rank < final.Swimmers[winner].Rank))
                    winner = i;
            }

            JArray values = new JArray();
            foreach (SwimFinalsMetric m in metrics ?? new List<SwimFinalsMetric>())
            {
                string unit = m.Unit == "s" ? "" : " " + m.Unit;
                double? won = winner >= 0 && winner < m.Finalists.Count ? m.Finalists[winner] : null;
                JObject o = new JObject();
                o["group"] = m.Group;
                o["label"] = m.Label;
                o["athlete"] = m.Athlete.HasValue ? m.Format(m.Athlete) + unit : "";
                o["rank"] = m.Rank > 0 ? m.Rank.ToString(CultureInfo.InvariantCulture) + "/" + (m.Count + 1).ToString(CultureInfo.InvariantCulture) : "";
                o["winner"] = won.HasValue ? m.Format(won) + unit : "";
                o["mean"] = m.Mean.HasValue ? m.Format(m.Mean) + unit : "";
                o["best"] = m.Best.HasValue ? m.Format(m.Best) + unit : "";
                o["diff"] = m.Athlete.HasValue && won.HasValue
                    ? (m.Athlete.Value - won.Value >= 0 ? "+" : "−") + Math.Abs(m.Athlete.Value - won.Value).ToString(m.Decimals == 0 ? "0" : m.Decimals == 1 ? "0.0" : "0.00", CultureInfo.InvariantCulture)
                    : "";
                values.Add(o);
            }

            f["metrics"] = values;
            return f;
        }

        /// <summary>
        /// Technical analysis: values of each start and turn, angles and snapshots (times from the origin of their phase).
        /// </summary>
        private static JObject Tech(SwimRace race, List<SwimTechPhase> phases, SwimTiming timing, long timeOrigin)
        {
            JObject tech = new JObject();
            JArray list = new JArray();
            phases = phases ?? new List<SwimTechPhase>();
            foreach (SwimTechPhase p in phases)
            {
                // (2.54.0) A swim of 25 m also with only its times.
                if (p.Values.Count == 0 && !(p.SwimTest && p.Swim != null && p.Swim.Computed != null && p.Swim.Computed.Rows.Any(x => x.T.HasValue)))
                    continue;

                JObject o = new JObject();
                o["id"] = p.Id;
                o["kind"] = p.Kind == SwimPhaseKind.Turn ? "turn" : "start";
                o["wall"] = p.Wall;
                o["attempt"] = p.Attempt;
                o["label"] = p.TitleGreek ?? p.Title;
                // (2.41.0) The entry of a start is the head's (Apps Script 2.27.0 compares it only with an entry of the head).
                if (p.Kind == SwimPhaseKind.Start)
                    o["entryHead"] = p.EntryHead;
                JObject values = new JObject();
                foreach (KeyValuePair<string, double> pair in p.Values)
                    values[pair.Key] = pair.Value;
                o["values"] = values;
                // (2.54.0) A swim of 25 m: its 25 m as Kinovea measured them (the same numbers as the video) and its comparison.
                if (p.SwimTest)
                {
                    o["swimTest"] = true;
                    if (p.Swim != null)
                        o["swim"] = p.Swim.ToJson();
                    SwimTestSnapshot cmp;
                    if (race.SwimTestCompare != null && race.SwimTestCompare.TryGetValue(p.Id, out cmp) && cmp != null)
                        o["swimCompare"] = cmp.ToJson(race);
                }

                list.Add(o);
            }

            tech["phases"] = list;

            Func<long, SwimTechPhase> phaseOf = ts => SwimTechCalculator.PhaseAt(phases, ts);
            Func<long, SwimTechPhase, double> seconds = (ts, phase) =>
                Math.Round(timing.Seconds(ts, phase != null ? phase.Origin : (race.StartTimestamp ?? timeOrigin)), 3);

            JArray angles = new JArray();
            foreach (SwimAngle a in race.Angles)
            {
                double? deg = a.Degrees;
                if (!deg.HasValue)
                    continue;

                SwimTechPhase phase = phaseOf(a.Timestamp);
                JObject o = new JObject();
                o["id"] = a.Id;
                o["name"] = string.IsNullOrWhiteSpace(a.Name) ? "Γωνία" : a.Name.Trim();
                o["t"] = seconds(a.Timestamp, phase);
                o["deg"] = Math.Round(deg.Value, 1);
                o["phase"] = phase != null ? phase.Id : "";
                angles.Add(o);
            }

            tech["angles"] = angles;

            JArray snapshots = new JArray();
            foreach (SwimSnapshot s in race.Snapshots)
            {
                // (2.42.0) The snapshots of the exchanges of a relay go with them (relayExchanges), for the PDF.
                if (SwimRelay.IsExchangeSnapshot(s))
                    continue;
                SwimTechPhase phase = phaseOf(s.Timestamp);
                JObject o = new JObject();
                o["id"] = s.Id;
                o["t"] = seconds(s.Timestamp, phase);
                o["phase"] = phase != null ? phase.Id : "";
                o["stage"] = s.Stage ?? "";
                o["event"] = s.Event ?? "";
                o["comment"] = s.Comment ?? "";
                o["fileId"] = s.FileId ?? "";
                o["eliteFileId"] = s.EliteFileId ?? "";
                o["eliteLabel"] = s.EliteLabel ?? "";
                o["eliteComment"] = s.EliteComment ?? "";
                if (s.Width > 0 && s.Height > 0)
                {
                    o["w"] = s.Width;
                    o["h"] = s.Height;
                }

                snapshots.Add(o);
            }

            tech["snapshots"] = snapshots;
            JObject extra = new JObject();
            extra["notes"] = race.TechNotes ?? "";
            tech["values"] = extra;
            JObject sheets;
            JArray evals = TechEvals(race, phases, timing, out sheets);
            if (evals.Count > 0)
            {
                tech["evals"] = evals;
                tech["sheets"] = sheets;
            }

            return tech;
        }

        /// <summary>
        /// (2.13.0) The evaluations with the sheets of criteria. The texts of each sheet used go once (sheets: the catalogue stays on the
        /// computer, the texts in the language of the analysis): its phases and points with what to correct and the target of the
        /// measurement. Each evaluation has the scores by point (v: 1 ✓, 0 ✗, -1 –; a: 🤖 auto), what the program measured (m) and the
        /// image of an error (f), and the level of the sheet's table.
        /// </summary>
        private static JArray TechEvals(SwimRace race, List<SwimTechPhase> phases, SwimTiming timing, out JObject sheets)
        {
            JArray list = new JArray();
            sheets = new JObject();
            if (race.TechEvals == null || race.TechEvals.Count == 0)
                return list;

            SwimTechSheetCatalog cat = SwimTechSheetCatalog.Current;
            string lang = SwimLang.Code;
            Dictionary<string, Dictionary<string, SwimTechMeasure>> measured = new Dictionary<string, Dictionary<string, SwimTechMeasure>>();
            foreach (SwimTechEval e in race.TechEvals)
            {
                SwimTechSheet sheet = cat.Sheet(e.SheetId);
                SwimTechPhase phase = phases.FirstOrDefault(p => p.Id == e.PhaseId);
                if (sheet == null || phase == null || (e.Scores.Count == 0 && string.IsNullOrEmpty(e.Notes)))
                    continue;

                if (sheets[sheet.Id] == null)
                    sheets[sheet.Id] = SheetTexts(cat, sheet, lang);

                Dictionary<string, SwimTechMeasure> m;
                if (!measured.TryGetValue(phase.Id, out m))
                {
                    m = SwimTechEvaluator.Measure(race, phase, timing, cat);
                    measured[phase.Id] = m;
                }

                JObject o = new JObject();
                o["id"] = e.Id;
                o["phase"] = phase.Id;
                o["phaseLabel"] = lang == "en" ? phase.Title : (phase.TitleGreek ?? phase.Title);
                o["phaseKind"] = phase.Kind == SwimPhaseKind.Turn ? "turn" : "start";
                o["sheet"] = sheet.Id;
                o["date"] = e.Date ?? "";
                o["notes"] = e.Notes ?? "";

                JObject scores = new JObject();
                foreach (SwimTechSheetItem it in sheet.Items)
                {
                    JObject x = new JObject();
                    SwimTechScore sc;
                    if (e.Scores.TryGetValue(it.Key, out sc))
                    {
                        x["v"] = sc.Value;
                        if (sc.Auto)
                            x["a"] = 1;
                        SwimSnapshot snap = string.IsNullOrEmpty(sc.SnapshotId) ? null : race.Snapshots.FirstOrDefault(s => s.Id == sc.SnapshotId);
                        if (snap != null && !string.IsNullOrEmpty(snap.FileId))
                            x["f"] = snap.FileId;
                    }

                    SwimTechMeasure me;
                    if (it.Criterion.Check != null && m.TryGetValue(it.Criterion.Check, out me))
                        x["m"] = me.Text;
                    if (x.Count > 0)
                        scores[it.Key] = x;
                }

                o["scores"] = scores;

                SwimTechLevelTable table;
                SwimTechMeasure lm;
                if (!string.IsNullOrEmpty(sheet.Levels) && cat.Levels.TryGetValue(sheet.Levels, out table) && m.TryGetValue(sheet.Levels, out lm))
                {
                    JObject level = new JObject();
                    level["label"] = table.Label.In(lang);
                    level["value"] = Math.Round(lm.Value, 2);
                    level["text"] = lm.Text;
                    int? lv = SwimTechEvaluator.LevelOf(cat, sheet.Levels, race.Style, race.AthleteGender, lm.Value);
                    if (lv.HasValue && lm.Confidence >= 1.0)
                    {
                        level["level"] = lv.Value;
                        level["levels"] = table.Count(race.Style, SwimTechEvaluator.GenderCode(race.AthleteGender));
                    }

                    o["level"] = level;
                }

                list.Add(o);
            }

            return list;
        }

        /// <summary>(2.13.0) The texts of a sheet for the report: title, source, its phases and points (number, text, what to correct, target).</summary>
        private static JObject SheetTexts(SwimTechSheetCatalog cat, SwimTechSheet sheet, string lang)
        {
            JObject s = new JObject();
            s["title"] = sheet.Title.In(lang);
            s["source"] = sheet.Source ?? "";
            s["scored"] = sheet.Scored;
            JArray groups = new JArray();
            foreach (SwimTechSheetPhase ph in sheet.Phases)
            {
                JObject g = new JObject();
                g["label"] = ph.Label.In(lang);
                JArray items = new JArray();
                foreach (SwimTechSheetItem it in ph.Items)
                {
                    JObject x = new JObject();
                    x["n"] = it.N ?? "";
                    x["key"] = it.Key;
                    x["text"] = it.Criterion.Label.In(lang);
                    x["level"] = it.Criterion.Level;
                    if (it.Criterion.Cue != null && it.Criterion.Cue.In(lang).Length > 0)
                        x["cue"] = it.Criterion.Cue.In(lang);
                    SwimTechCheck check = cat.CheckOf(it.Criterion);
                    if (check != null && check.GoodText.Length > 0)
                        x["target"] = check.GoodText;
                    items.Add(x);
                }

                g["items"] = items;
                groups.Add(g);
            }

            s["groups"] = groups;
            return s;
        }

        private static JArray Times(System.Collections.Generic.List<double> list)
        {
            JArray array = new JArray();
            foreach (double t in list)
                array.Add(SwimCalculator.Ms(t));
            return array;
        }
    }
}
