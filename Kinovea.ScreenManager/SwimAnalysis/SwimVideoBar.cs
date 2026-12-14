#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Media;
using System.Text;
using System.Windows.Forms;
using Kinovea.Services;
using Look = Kinovea.ScreenManager.SwimBarLook;

namespace Kinovea.ScreenManager
{
    /// <summary>The look of a button of the analysis on the video (SwimBarButton).</summary>
    internal enum SwimBarLook
    {
        Normal,
        Primary,
        Danger,
        Quiet
    }

    /// <summary>
    /// A button of the analysis on the video, without its place (2.9.5): drawn in the bars beside the image (SwimVideoBar, which
    /// places it) and around the round button of the full screen (SwimHudDial). One list of buttons for both.
    /// </summary>
    internal sealed class SwimBarButton
    {
        public string Id;
        public string Text;

        /// <summary>The value already measured (in the bar, before the key).</summary>
        public string Value;

        /// <summary>The key of its command (a badge in the bar); empty or null for a button that is not a key of the player.</summary>
        public string Key;
        public SwimBarLook Look;
        public bool Dim;
        public string Tip;
        public Action Click;

        /// <summary>The round button stays open after it (from stroke to stroke, from phase to phase).</summary>
        public bool Repeat;

        /// <summary>
        /// (2.39.1) A small button beside it in the left bar, at its right: the 📍 of the distance of its event (Value: the distance now).
        /// Not on the round button of the full screen.
        /// </summary>
        public SwimBarButton Side;

        /// <summary>
        /// (2.46.0) The distance of its event in a box under it in the left bar (typed, the wheel, the arrows, as the box of the window),
        /// with the 📍 (Side) beside the box; null: none. Not on the round button of the full screen.
        /// </summary>
        public SwimBarEvent Distance;

        /// <summary>(2.46.0) The words before the box of the distance ("απόσταση εξόδου").</summary>
        public string DistanceLabel;
    }

    /// <summary>
    /// A bar of the swim analysis on one side of the video, in the black area next to the image (the player screen keeps
    /// that room free, see SwimAnalysisManager.LayoutVideoBars).
    /// Left: the race time and the buttons of the marks of the phase, in the order of the events, as the tabs of the window.
    /// Right: the phase, the checkpoints, the last message and the window of the analysis.
    /// Drawn like the graphics on the video: dark cards with a colored edge. The bar never takes the keyboard focus,
    /// so the keys of the analysis keep going to the video.
    /// </summary>
    internal sealed partial class SwimVideoBar : Control
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>Edge of the checkpoints card: the color of the athlete in the velocity chart of the video.</summary>
        private static readonly Color colorSplits = Color.FromArgb(255, 184, 0);

        // The tabs of the bars in the language of the analysis.
        private static string[] raceTabs
        {
            get { return new string[] { SwimLang.T("ΕΚΚ."), SwimLang.T("ΚΟΛ."), SwimLang.T("ΣΤΡ."), SwimLang.T("ΤΕΡ.") }; }
        }

        private static string[] raceTabTips
        {
            get { return new string[] { SwimLang.T("Εκκίνηση"), SwimLang.T("Κολύμβηση"), SwimLang.T("Στροφή"), SwimLang.T("Τερματισμός") }; }
        }

        private static string[] techTabs
        {
            get { return new string[] { SwimLang.T("ΕΚΚΙΝ."), SwimLang.T("ΣΤΡΟΦΗ"), SwimLang.T("ΕΡΓΑΛ.") }; }
        }

        private static string[] techTabTips
        {
            get { return new string[] { SwimLang.T("Φάσεις της εκκίνησης"), SwimLang.T("Φάσεις της στροφής"), SwimLang.T("Στιγμιότυπα και γωνίες") }; }
        }

        private static string StrokeTip { get { return SwimLang.T("Σε κάθε είσοδο χεριού. Ελεύθερο/ύπτιο: κάθε χέρι · πεταλούδα/πρόσθιο: κάθε κύκλος."); } }

        /// <summary>A part of the bar that reacts to the mouse: a button, a tab, a checkpoint.</summary>
        private sealed class Item
        {
            public string Id;
            public RectangleF Bounds;
            public string Tip;
            public Action Click;
        }

        /// <summary>A button of a mark: its command, its text and the value already measured.</summary>
        private sealed class Btn
        {
            public string Id;
            public PlayerScreenCommands Command;
            public string Text;
            public string Value;
            public bool Primary;
            public bool Dim;
            public string Tip;

            /// <summary>Instead of the command (a button that is not a key of the player).</summary>
            public Action Action;

            /// <summary>(2.39.1) The distance of its event, measured with the 📍 beside it (None: no 📍), and the wall of a turn.</summary>
            public SwimPickTarget Measure;
            public int MeasureWall;
        }

        private readonly SwimAnalysisManager manager;
        private readonly bool left;
        private readonly ToolTip toolTip = new ToolTip { InitialDelay = 600, ReshowDelay = 150, AutoPopDelay = 15000 };
        private List<Item> items = new List<Item>();
        private string hoverId;
        private string pressedId;
        private string tipId;
        private string signature = "";
        private Dictionary<PlayerScreenCommands, string> keys;
        private float scale = 1f;

        // Tab chosen with the mouse (-1: the tab follows the phase of the video) and the phase of the video then:
        // the choice holds until the video is in another phase.
        private int manualTab = -1;
        private int manualFrom = -1;

        public SwimVideoBar(SwimAnalysisManager manager, bool left)
        {
            this.manager = manager;
            this.left = left;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            BackColor = Color.Black;
            ForeColor = SwimTheme.Text;

            // (2.37.0) The wheel over the lists of the right bar (SwimVideoBar.List.cs).
            if (!left)
                Application.AddMessageFilter(this);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (!left)
                    Application.RemoveMessageFilter(this);
                if (editor != null)
                {
                    Control c = editor;
                    editor = null;
                    editId = null;
                    c.Dispose();
                }

                toolTip.Dispose();
                if (spotTimer != null)
                {
                    spotTimer.Stop();
                    spotTimer.Dispose();
                    spotTimer = null;
                }
            }

            base.Dispose(disposing);
        }

        #region The assistant (2.26.1)
        /// <summary>Seconds a button stays lit by «Δείξε μου» of the assistant (a click on the bar ends it before).</summary>
        internal const int SpotSeconds = 10;

        private string spotId;
        private DateTime spotEnd;
        private Timer spotTimer;

        /// <summary>
        /// «Δείξε μου» of the digital assistant for a button of this bar: its tab shown (a race: the start light in ΕΚΚ., the whole race
        /// in ΚΟΛ., the pilot in either), the button lit with «ΕΔΩ» for some seconds. False when the bar does not draw it now.
        /// </summary>
        internal bool Spot(string id)
        {
            SwimRace race = manager.Race;
            if (!left || race == null || IsDisposed || !IsHandleCreated || !Visible)
                return false;

            bool tech = race.IsTraining || manager.TechnicalView;
            if (!tech)
            {
                int automatic;
                int shown = ShownTab(false, out automatic);
                int tab = id == "start-light" ? 0 : id == "auto-race" ? 1 : id == "auto-pilot" ? (shown <= 1 ? shown : 1) : shown;
                if (tab != shown)
                    ChooseTab(tab, automatic);
            }

            spotId = id;
            spotEnd = DateTime.Now.AddSeconds(SpotSeconds);
            Refresh();
            if (!items.Any(i => i.Id == id))
            {
                EndSpot();
                return false;
            }

            if (spotTimer == null)
            {
                spotTimer = new Timer { Interval = 60 };
                spotTimer.Tick += SpotTick;
            }

            spotTimer.Start();
            return true;
        }

        /// <summary>The button lit now (null: none).</summary>
        internal string Spotted
        {
            get { return spotId; }
        }

        internal void EndSpot()
        {
            if (spotTimer != null)
                spotTimer.Stop();
            if (spotId != null)
            {
                spotId = null;
                Invalidate();
            }
        }

        private void SpotTick(object sender, EventArgs e)
        {
            if (spotId == null || IsDisposed || DateTime.Now >= spotEnd)
            {
                EndSpot();
                return;
            }

            Item item = items.FirstOrDefault(i => i.Id == spotId);
            if (item == null)
                return;

            RectangleF around = item.Bounds;
            around.Inflate(S(10), S(14));
            Invalidate(Rectangle.Round(around));
        }

        /// <summary>The button lit by «Δείξε μου»: a glow that breathes, a clear edge and the tag «ΕΔΩ» on its corner.</summary>
        private void DrawSpot(Graphics g, RectangleF r)
        {
            double phase = (DateTime.Now.Ticks / TimeSpan.TicksPerMillisecond % 1200) / 1200.0;
            int alpha = Math.Max(40, Math.Min(230, (int)Math.Round(135 + 95 * Math.Sin(phase * 2 * Math.PI))));
            RectangleF outer = RectangleF.Inflate(r, S(3), S(3));
            using (GraphicsPath path = SwimTheme.Rounded(outer, 8))
            using (Pen glow = new Pen(Color.FromArgb(alpha, SwimTheme.Accent), S(3)))
                g.DrawPath(glow, path);
            SwimTheme.DrawRounded(g, SwimTheme.AccentPale, r, 6);

            string tag = SwimLang.English ? "HERE" : "ΕΔΩ";
            Font font = SwimTheme.Ui(7f, FontStyle.Bold);
            Size ts = TextRenderer.MeasureText(g, tag, font, Size.Empty, TextFormatFlags.NoPadding);
            float tw = ts.Width + S(10), th = ts.Height + S(4);
            RectangleF box = new RectangleF(r.Right - tw - S(6), r.Top - th / 2, tw, th);
            if (box.Top < S(1))
                box.Y = r.Top + S(2);
            SwimTheme.FillRounded(g, SwimTheme.Accent, box, 3);
            Write(g, tag, font, box, SwimTheme.Back, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
        #endregion

        protected override void WndProc(ref Message m)
        {
            // No context menu of the video on the bars (the right click would go up to the viewport).
            const int WM_CONTEXTMENU = 0x007B;
            if (m.Msg == WM_CONTEXTMENU)
                return;

            base.WndProc(ref m);
        }

        #region Refresh
        /// <summary>Redraw if what the bar shows has changed (timer of the analysis).</summary>
        public void RefreshIfChanged()
        {
            string current = Signature();
            if (current == signature)
                return;

            signature = current;
            Invalidate();
        }

        public void RefreshNow()
        {
            signature = Signature();
            Invalidate();
        }

        private string Signature()
        {
            SwimRace race = manager.Race;
            if (race == null)
                return "";

            StringBuilder b = new StringBuilder();
            b.Append(race.Id).Append('|').Append(manager.DataVersion).Append('|').Append(manager.CurrentVideoTimestamp).Append('|');
            b.Append(manager.LastStatus).Append('|').Append(manager.LastStatusIsWarning).Append('|');
            b.Append((int)manager.SyncState).Append('|').Append(manager.SyncMessage).Append('|').Append(race.SheetName).Append('|');
            b.Append(manager.PanelOpen).Append('|').Append(manager.TechnicalView).Append('|').Append((int)manager.PickTarget).Append('|');
            b.Append((int)manager.PendingMeasure).Append('|').Append(manager.PendingWall).Append('|');
            b.Append(manager.Settings.AutoStrokes).Append('|').Append(manager.Settings.IsConfigured).Append('|');
            b.Append(manager.AutoStrokesRunning).Append('|').Append(manager.StrokeSessionWall).Append('|');
            b.Append(race.Athlete).Append('|').Append(race.Lane).Append('|').Append(race.Style).Append('|');
            b.Append(race.Distance).Append('|').Append(race.Pool).Append('|').Append(race.Kind).Append('|');
            b.Append(manager.Settings.ReelOverlay).Append('|').Append(manager.PickingTrack).Append('|').Append(manager.TrackDescription).Append('|');
            b.Append(manager.Settings.VideoGraphics).Append('|').Append(manager.Settings.HudLayout).Append('|');
            b.Append(manager.SkeletonRunning).Append('|').Append(manager.SkeletonDescription).Append('|');
            b.Append(race.Proposals.Count).Append('|').Append(manager.Reviewing).Append('|');
            b.Append(manager.CurrentProposal != null ? manager.CurrentProposal.Id : "").Append('|');
            b.Append(manager.PilotWaiting).Append('|').Append(manager.PilotDoubtful).Append('|').Append(manager.StartLightRunning).Append('|');
            b.Append(manager.CanCreatePackage).Append('|').Append(manager.Settings.BarListTab).Append('|');
            b.Append(race.Competition).Append('|').Append(race.Location).Append('|').Append(race.Round).Append('|').Append(race.Date).Append('|');
            b.Append(race.ResultsLink).Append('|').Append(race.AthleteId).Append('|').Append(race.Checkpoints != null ? race.Checkpoints.Count : 0);
            return b.ToString();
        }
        #endregion

        #region Mouse
        private Item HitTest(Point p)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (items[i].Bounds.Contains(p))
                    return items[i];
            }

            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Item item = HitTest(e.Location);
            string id = item != null ? item.Id : null;
            if (id != hoverId)
            {
                hoverId = id;
                Cursor = item != null && item.Click != null ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }

            if (id != tipId)
            {
                tipId = id;
                toolTip.SetToolTip(this, item != null && item.Tip != null ? item.Tip : "");
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverId = null;
            pressedId = null;
            tipId = null;
            toolTip.SetToolTip(this, "");
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
                return;

            // As a click on the video: this screen is the active one and gets the keys.
            manager.BarClicked();
            EndSpot();
            Item item = HitTest(e.Location);
            pressedId = item != null && item.Click != null ? item.Id : null;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left)
                return;

            Item item = HitTest(e.Location);
            string pressed = pressedId;
            pressedId = null;
            Invalidate();

            // After the mouse up is over (capture released): the action may open a dialog or remove the bars.
            if (item != null && pressed != null && item.Id == pressed && item.Click != null && IsHandleCreated)
                BeginInvoke(item.Click);
        }

        private void Run(PlayerScreenCommands command)
        {
            if (!manager.ExecuteBarCommand(command))
                SystemSounds.Beep.Play();
        }

        private void ChooseTab(int tab, int automatic)
        {
            manualTab = tab == automatic ? -1 : tab;
            manualFrom = automatic;
            Invalidate();
        }
        #endregion

        #region Painting
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.Black);
            List<Item> list = new List<Item>();
            try
            {
                scale = Math.Max(1f, DeviceDpi / 96f);
                SwimRace race = manager.Race;
                if (race != null && Width >= S(120) && Height >= S(200))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    bool tech = race.IsTraining || manager.TechnicalView;
                    if (left)
                        PaintLeft(g, list, race, tech);
                    else
                        PaintRight(g, list, race, tech);
                }
            }
            catch (Exception ex)
            {
                log.Error("Error while drawing a bar of the swim analysis.", ex);
            }

            items = list;
        }

        private float S(float value)
        {
            return value * scale;
        }

        /// <summary>Left: time, tabs of the phases, buttons of the marks of the phase, undo.</summary>
        private void PaintLeft(Graphics g, List<Item> list, SwimRace race, bool tech)
        {
            float pad = S(8);
            RectangleF area = new RectangleF(pad, pad, Width - 2 * pad, Height - 2 * pad);

            RectangleF undo = new RectangleF(area.Left, area.Bottom - S(32), area.Width, S(32));
            DrawButton(g, list, UndoButton(), undo);

            float top = PaintLive(g, area, race, tech) + S(8);

            // The tabs follow the phase of the video; a click shows another phase until the video is in another phase.
            string[] names = tech ? techTabs : raceTabs;
            string[] tips = tech ? techTabTips : raceTabTips;
            int automatic;
            int tab = ShownTab(tech, out automatic);

            RectangleF strip = new RectangleF(area.Left, top, area.Width, S(26));
            DrawTabs(g, list, strip, names, tips, tab, automatic);
            top = strip.Bottom + S(6);

            string title;
            List<SwimBarButton> buttons = MarkButtons(race, tech, tab, out title);
            bool autoRow = !tech && manager.Settings.AutoStrokes && tab <= 2;
            PaintButtons(g, list, new RectangleF(area.Left, top, area.Width, undo.Top - S(8) - top), title, buttons, autoRow, tech);
        }

        /// <summary>Right: phase and values, checkpoints, last message, window of the analysis and sending.</summary>
        private void PaintRight(Graphics g, List<Item> list, SwimRace race, bool tech)
        {
            float pad = S(8);
            RectangleF area = new RectangleF(pad, pad, Width - 2 * pad, Height - 2 * pad);
            float bottom = PaintActions(g, list, area, race) - S(8);
            float top = PaintInfo(g, area, race, tech) + S(8);
            bottom = PaintStatus(g, list, area, top, bottom);
            if (!tech)
                PaintList(g, list, new RectangleF(area.Left, top, area.Width, bottom - top), race);
            else
                listArea = RectangleF.Empty;
        }

        /// <summary>Card of the time: race time (or time of the start / turn in the technical analysis) and chips.</summary>
        private float PaintLive(Graphics g, RectangleF area, SwimRace race, bool tech)
        {
            string caption;
            string clock = "–";
            bool warn = false;
            List<SwimChip> chips = new List<SwimChip>();
            if (tech)
            {
                SwimTechPhase phase = manager.CurrentTechPhase;
                long? now = manager.CurrentVideoTimestamp;
                caption = SwimLang.T("ΤΕΧΝΙΚΗ ΑΝΑΛΥΣΗ");
                if (phase != null && now.HasValue)
                {
                    double t = manager.Timing.Seconds(now.Value, phase.Origin);
                    clock = (t < 0 ? "−" : "") + Math.Abs(t).ToString("0.00", CultureInfo.InvariantCulture);
                    caption = phase.Kind == SwimPhaseKind.Start ? SwimLang.T("ΑΠΟ ΤΟ ΣΗΜΑ") : SwimLang.T("ΑΠΟ ΤΗΝ ΕΠΑΦΗ");
                    SwimTechPhase owner;
                    int? next = SwimTechCalculator.NextOffset(race, manager.Timing, manager.TechPhases, now.Value, out owner);
                    if (next.HasValue)
                    {
                        string text = (next.Value < 0 ? "−5" : (owner != null && owner.Kind == SwimPhaseKind.Turn ? "+" : "") + next.Value.ToString(CultureInfo.InvariantCulture)) + race.Unit;
                        chips.Add(new SwimChip(SwimLang.T("T ΕΠΟΜΕΝΟ"), text, SwimTheme.Accent));
                    }

                    int kicks = phase.Kicks.Count(k => k <= t + 1e-6);
                    chips.Add(new SwimChip(SwimLang.T("ΔΕΛΦΙΝΙΣΜΟΙ"), kicks.ToString(CultureInfo.InvariantCulture), SwimTheme.Text));
                }
            }
            else
            {
                double? now = NowTime;
                if (now.HasValue)
                    clock = now.Value >= 60 ? SwimReference.FormatTime(now.Value) : now.Value.ToString("0.00", CultureInfo.InvariantCulture);

                warn = !race.StartTimestamp.HasValue;
                caption = warn ? SwimLang.T("ΧΩΡΙΣ ΣΗΜΑ ΕΚΚΙΝΗΣΗΣ") : SwimLang.T("ΧΡΟΝΟΣ ΑΓΩΝΑ");

                // (2.46.0) A relay, the video in leg 2–4: the time of the leg from its signal (the touch of the swimmer before), the race
                // time beside it.
                int leg = race == manager.Race ? manager.RelayLegAt(now) : 0;
                double? signal = leg >= 2 ? manager.RelayLegSignal(leg) : null;
                if (!warn && now.HasValue && signal.HasValue)
                {
                    chips.Add(new SwimChip(SwimLang.T("ΑΓΩΝΑΣ"), clock, SwimTheme.Text));
                    clock = FormatSeconds(Math.Max(0, now.Value - signal.Value));
                    caption = string.Format(CultureInfo.InvariantCulture, SwimLang.T("ΣΚΕΛΟΣ {0} · ΑΠΟ ΤΗΝ ΕΠΑΦΗ"), leg);
                }

                // (2.36.0) The checkpoint «Πέρασμα» marks at this frame, as its button says.
                int next = race == manager.Race ? manager.NextSplitAt() : race.NextCheckpoint();
                chips.Add(new SwimChip(SwimLang.T("ΕΠΟΜΕΝΟ"), next > 0 ? next.ToString(CultureInfo.InvariantCulture) + race.Unit : SwimLang.T("τέλος"), SwimTheme.Amber));
                chips.Add(new SwimChip(SwimLang.T("ΧΕΡΙΕΣ"), SwimCalculator.PressesSinceLastSplit(manager.Computed).ToString(CultureInfo.InvariantCulture), SwimTheme.Text));
            }

            float inner = S(10);
            float chipsTop = S(56);
            float chipHeight = S(28);
            float height = chips.Count > 0 ? ChipRows(g, chips, area.Left + inner, area.Top + chipsTop, area.Right - S(8), chipHeight, false) - area.Top + S(8) : S(58);
            RectangleF card = new RectangleF(area.Left, area.Top, area.Width, height);
            DrawCard(g, card, warn ? SwimTheme.Warn : SwimTheme.Accent);

            Font captionFont = SwimTheme.Ui(6.75f, FontStyle.Bold);
            string ev = EventText(race);
            Size es = TextRenderer.MeasureText(g, ev, captionFont, Size.Empty, TextFormatFlags.NoPadding);
            float evLeft = card.Right - S(8) - es.Width;
            Write(g, ev, captionFont, new RectangleF(evLeft, card.Top + S(7), es.Width + 2, es.Height + 2), SwimTheme.Dim, TextFormatFlags.Left | TextFormatFlags.SingleLine);
            Caption(g, caption, new RectangleF(card.Left + inner, card.Top + S(6), Math.Max(10, evLeft - card.Left - inner - S(6)), es.Height + 3),
                warn ? SwimTheme.Warn : SwimTheme.AccentLight);

            // The clock in thin glowing figures (HUD, 2.9.0).
            Font clockFont = SwimTheme.DisplayLight(23f);
            SizeF clockSize = g.MeasureString(clock, clockFont);
            float clockTop = card.Top + S(18) + (S(36) - clockSize.Height) / 2;
            SwimTheme.GlowText(g, clock, clockFont, Color.White, SwimTheme.Accent, new PointF(card.Left + S(5), clockTop), 1f);
            if (chips.Count > 0)
                ChipRows(g, chips, card.Left + inner, card.Top + chipsTop, card.Right - S(8), chipHeight, true);

            return card.Bottom;
        }

        /// <summary>Card with the buttons of the marks of a tab, one under the other (two columns if they don't fit).</summary>
        private void PaintButtons(Graphics g, List<Item> list, RectangleF space, string title, List<SwimBarButton> buttons, bool autoRow, bool skeletonRow = false)
        {
            if (buttons.Count == 0 || space.Height < S(70))
                return;

            float inner = S(10);
            float header = S(26);
            float spacing = S(5);
            // The skeleton row, the proposals' row and (a training video, 2.9.9) the autopilot's row.
            bool pilotRow = skeletonRow && manager.Race != null && manager.Race.IsTraining && !manager.Reviewing;
            float autoHeight = pilotRow ? 3 * S(26) + 2 * S(4) + S(8) : skeletonRow ? 2 * S(26) + S(4) + S(8) : autoRow ? S(26) + S(8) : 0;
            int n = buttons.Count;
            // (2.46.0) The box of the distance of an event in a row of its own under its button (the 📍 beside the box).
            float distanceHeight = S(24);
            int distances = buttons.Count(x => x.Distance != null);
            float room = space.Height - header - S(8) - autoHeight - distances * (distanceHeight + spacing);
            int columns = 1;
            float bh = (room - (n - 1) * spacing) / n;
            if (bh < S(24))
            {
                columns = 2;
                int rows = (n + 1) / 2;
                bh = (room - (rows - 1) * spacing) / rows;
            }

            // Few buttons (swimming, finish): bigger, as the keys of a timing console.
            bh = Math.Max(S(20), Math.Min(S(n <= 3 ? 50 : 38), bh));
            int rowCount = (n + columns - 1) / columns;
            float height = header + rowCount * bh + (rowCount - 1) * spacing + distances * (distanceHeight + spacing) + autoHeight + S(8);
            RectangleF card = new RectangleF(space.Left, space.Top, space.Width, Math.Min(space.Height, height));
            DrawCard(g, card, SwimTheme.Accent);
            Caption(g, title, new RectangleF(card.Left + inner, card.Top + S(7), card.Width - inner - S(8), S(15)), SwimTheme.AccentLight);

            float x0 = card.Left + inner;
            float width = card.Right - S(8) - x0;
            float columnWidth = columns == 1 ? width : (width - spacing) / 2;
            float y0 = card.Top + header;
            float y = y0;
            bool full = false;
            for (int row = 0; row < rowCount && !full; row++)
            {
                List<SwimBarButton> under = new List<SwimBarButton>();
                for (int column = 0; column < columns; column++)
                {
                    int i = row * columns + column;
                    if (i >= n)
                        break;

                    RectangleF r = new RectangleF(x0 + column * (columnWidth + spacing), y, columnWidth, bh);
                    if (r.Bottom > card.Bottom - S(2))
                    {
                        full = true;
                        break;
                    }

                    SwimBarButton b = buttons[i];
                    if (b.Distance != null)
                    {
                        // (2.46.0) Its distance in the row under it, with the 📍.
                        DrawButton(g, list, b.Id, r, b.Text, columns == 1 ? b.Value : null, b.Key, b.Look, b.Dim, b.Tip, b.Click);
                        under.Add(b);
                        continue;
                    }

                    if (b.Side != null)
                    {
                        // (2.39.1) The 📍 of the distance of the event at the right of its row.
                        float side = columns == 1 ? S(40) : S(28);
                        RectangleF main = new RectangleF(r.Left, r.Top, r.Width - side - S(4), r.Height);
                        DrawButton(g, list, b.Id, main, b.Text, columns == 1 ? b.Value : null, b.Key, b.Look, b.Dim, b.Tip, b.Click);
                        DrawPin(g, list, b.Side, new RectangleF(main.Right + S(4), r.Top, side, r.Height));
                        continue;
                    }

                    DrawButton(g, list, b.Id, r, b.Text, columns == 1 ? b.Value : null, b.Key, b.Look, b.Dim, b.Tip, b.Click);
                }

                y += bh + spacing;
                foreach (SwimBarButton b in under)
                {
                    RectangleF d = new RectangleF(x0, y, width, distanceHeight);
                    if (d.Bottom > card.Bottom - S(2))
                    {
                        full = true;
                        break;
                    }

                    DrawDistanceRow(g, list, b, d);
                    y += distanceHeight + spacing;
                }
            }

            float ay = y0 + rowCount * (bh + spacing) + distances * (distanceHeight + spacing) - spacing + S(8);
            if (skeletonRow && ay + S(26) <= card.Bottom)
            {
                // Skeleton of the swimmer (one click) and its angles at the frame.
                float sq = S(28);
                List<SwimBarButton> skeleton = SkeletonButtons();
                RectangleF skel = new RectangleF(x0, ay, (width - sq - S(8)) / 2, S(26));
                DrawButton(g, list, skeleton[0], skel);
                RectangleF angles = new RectangleF(skel.Right + S(4), ay, skel.Width, S(26));
                DrawButton(g, list, skeleton[1], angles);
                DrawButton(g, list, skeleton[2], new RectangleF(angles.Right + S(4), ay, sq, S(26)));

                // Automatic proposals: check them one by one (Enter, Delete, Esc on the video), or propose from the skeleton.
                float py = ay + S(30);
                if (py + S(26) > card.Bottom)
                    return;

                List<SwimBarButton> proposals = ProposalButtons();
                if (proposals.Count == 3)
                {
                    float third = (width - 2 * S(4)) / 3;
                    for (int i = 0; i < 3; i++)
                        DrawButton(g, list, proposals[i], new RectangleF(x0 + i * (third + S(4)), py, third, S(26)));
                }
                else if (proposals.Count == 2)
                {
                    RectangleF review = new RectangleF(x0, py, width - sq - S(4), S(26));
                    DrawButton(g, list, proposals[0], review);
                    DrawButton(g, list, proposals[1], new RectangleF(review.Right + S(4), py, sq, S(26)));
                }
                else
                {
                    DrawButton(g, list, proposals[0], new RectangleF(x0, py, width, S(26)));
                }

                // (2.9.9) A training video: the start or the turn read on its own, its events proposed for the check.
                float ty = py + S(30);
                if (pilotRow && ty + S(26) <= card.Bottom)
                    DrawButton(g, list, TechPilotButton(), new RectangleF(x0, ty, width, S(26)));
                return;
            }

            if (!autoRow)
                return;

            // Automatic strokes: choose the swimmer again, go from stroke to stroke, delete the stroke of the frame.
            if (ay + S(26) > card.Bottom)
                return;

            float small = S(28);
            RectangleF pick = new RectangleF(x0, ay, width - 3 * (small + S(4)), S(26));
            // The long text when the bar is wide enough for it.
            List<SwimBarButton> auto = AutoStrokeButtons(false);
            if (TextRenderer.MeasureText(g, auto[0].Text, SwimTheme.Ui(8.25f, FontStyle.Bold), Size.Empty, TextFormatFlags.NoPadding).Width > pick.Width - S(16))
                auto[0].Text = AutoStrokeButtons(true)[0].Text;
            DrawButton(g, list, auto[0], pick);
            RectangleF prev = new RectangleF(pick.Right + S(4), ay, small, S(26));
            DrawButton(g, list, auto[1], prev);
            RectangleF next = new RectangleF(prev.Right + S(4), ay, small, S(26));
            DrawButton(g, list, auto[2], next);
            DrawButton(g, list, auto[3], new RectangleF(next.Right + S(4), ay, small, S(26)));
        }

        /// <summary>
        /// (2.46.0) The distance of the event of a button in the row under it, as the box of the window: its words, the box (a click opens
        /// it: typed, the wheel, the arrows; the same value as the list of the events and the window) and the 📍 beside it.
        /// </summary>
        private void DrawDistanceRow(Graphics g, List<Item> list, SwimBarButton b, RectangleF r)
        {
            SwimRace race = manager.Race;
            if (race == null || b.Distance == null)
                return;

            float pinWidth = S(30);
            float boxWidth = Math.Min(S(86), Math.Max(S(58), r.Width * 0.4f));
            RectangleF pin = new RectangleF(r.Right - pinWidth, r.Top, pinWidth, r.Height);
            RectangleF box = new RectangleF((b.Side != null ? pin.Left - S(4) : r.Right) - boxWidth, r.Top + S(1), boxWidth, r.Height - S(2));

            // A thin line from the button above: the box is its distance.
            using (Pen line = new Pen(Color.FromArgb(110, SwimTheme.Accent), Math.Max(1f, S(1.5f))))
            {
                g.DrawLine(line, r.Left + S(5), r.Top - S(4), r.Left + S(5), r.Top + r.Height / 2);
                g.DrawLine(line, r.Left + S(5), r.Top + r.Height / 2, r.Left + S(10), r.Top + r.Height / 2);
            }

            // Its words whole («απόσταση εισόδου»), else «απόσταση» (the row is under its button: which one is seen).
            Font font = SwimTheme.Ui(7.5f, FontStyle.Regular);
            RectangleF words = new RectangleF(r.Left + S(13), r.Top, Math.Max(4, box.Left - r.Left - S(17)), r.Height);
            string label = b.DistanceLabel ?? SwimLang.T("απόσταση");
            if (TextRenderer.MeasureText(g, label, font, Size.Empty, TextFormatFlags.NoPadding).Width > words.Width)
                label = SwimLang.T("απόσταση");
            Write(g, label, font, words, SwimTheme.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (editId != b.Distance.Id)
                DrawValueBox(g, list, b.Distance, box, race);
            if (b.Side != null)
                DrawPin(g, list, b.Side, pin);
        }

        /// <summary>Phase of the race and its values: Δ with the reference, ΔΑΚ, automatic strokes (or the values of the technical analysis).</summary>
        private float PaintInfo(Graphics g, RectangleF area, SwimRace race, bool tech)
        {
            string value;
            List<SwimChip> chips = new List<SwimChip>();
            if (tech)
            {
                SwimTechPhase phase = manager.CurrentTechPhase;
                value = phase != null ? phase.Title : (race.IsTraining ? SwimLang.T("G: νέα εκκίνηση · W: νέα στροφή") : SwimLang.T("εκτός εκκίνησης / στροφής"));
                if (phase != null)
                {
                    string key = phase.Kind == SwimPhaseKind.Start ? "t15" : "out15";
                    double? v15 = phase.Value(key);
                    if (v15.HasValue)
                        chips.Add(new SwimChip(race.Mark15Text(phase.Kind == SwimPhaseKind.Start ? "15" + race.Unit : "→ +15" + race.Unit), v15.Value.ToString("0.00", CultureInfo.InvariantCulture), SwimTheme.Green));
                }

                chips.Add(new SwimChip(SwimLang.T("ΣΤΙΓΜΙΟΤΥΠΑ"), race.Snapshots.Count.ToString(CultureInfo.InvariantCulture), SwimTheme.Text));
                chips.Add(new SwimChip(SwimLang.T("ΓΩΝΙΕΣ"), race.Angles.Count.ToString(CultureInfo.InvariantCulture), SwimTheme.Text));
            }
            else
            {
                value = PhaseName(race, manager.CurrentPhase);
                double? now = manager.CurrentRaceTime;
                SwimComputed c = manager.Computed;
                if (now.HasValue && c.Reference != null)
                {
                    SwimRow last = c.Rows.Where(r => r.Delta.HasValue && r.PassedAt(now.Value)).OrderBy(r => r.OnVideo).LastOrDefault();
                    if (last != null)
                        chips.Add(new SwimChip(SwimLang.T("Δ ") + race.DLabel(last.D) + race.Unit, SwimReference.FormatDelta(last.Delta.Value), last.Delta.Value > 0.0049 ? SwimTheme.Red : SwimTheme.Green));
                }

                if (now.HasValue)
                {
                    SwimBlock block = c.Blocks
                        .Where(b => b.Dak.HasValue && c.Rows.Any(r => r.D == b.To && r.PassedAt(now.Value)))
                        .OrderBy(b => b.To)
                        .LastOrDefault();
                    if (block != null)
                        chips.Add(new SwimChip(SwimLang.T("ΔΑΚ ") + block.From + "-" + block.To, block.Dak.Value.ToString("0.00", CultureInfo.InvariantCulture), SwimTheme.Amber));
                }

                string auto = AutoStrokesState(race);
                if (auto != null)
                    chips.Add(new SwimChip(SwimLang.T("ΑΥΤΟΜΑΤΕΣ ΧΕΡΙΕΣ"), auto, SwimTheme.Accent));
            }

            float inner = S(10);
            float chipsTop = S(48);
            float chipHeight = S(28);
            float height = chips.Count > 0 ? ChipRows(g, chips, area.Left + inner, area.Top + chipsTop, area.Right - S(8), chipHeight, false) - area.Top + S(8) : S(48);
            RectangleF card = new RectangleF(area.Left, area.Top, area.Width, height);
            DrawCard(g, card, SwimTheme.Amber);
            Caption(g, tech ? SwimLang.T("ΦΑΣΗ ΤΕΧΝΙΚΗΣ ΑΝΑΛΥΣΗΣ") : SwimLang.T("ΦΑΣΗ"), new RectangleF(card.Left + inner, card.Top + S(6), card.Width - inner - S(8), S(14)),
                SwimTheme.AccentLight);
            Write(g, value, SwimTheme.Display(13f), new RectangleF(card.Left + inner, card.Top + S(19), card.Width - inner - S(8), S(26)), SwimTheme.Accent,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (chips.Count > 0)
                ChipRows(g, chips, card.Left + inner, card.Top + chipsTop, card.Right - S(8), chipHeight, true);

            return card.Bottom;
        }

        /// <summary>
        /// The checkpoints: time, velocity and strokes, the next one in amber. A click on a checkpoint shows its frame.
        /// With many checkpoints, the ones around the next one (2.37.0: or where the wheel scrolled them, until the next one changes).
        /// 'card': the place of the list in the card, under its tabs.
        /// </summary>
        private void PaintSplits(Graphics g, List<Item> list, RectangleF card, SwimRace race)
        {
            if (card.Height < S(50))
                return;

            List<SwimRow> rows = manager.Computed.Rows;
            float rx = card.Left + S(7);
            float rw = card.Right - S(5) - rx;
            float colD = rx + S(5);
            float colT = rx + rw * 0.57f;
            float colV = rx + rw * 0.78f;
            float colS = rx + rw - S(5);
            RectangleF head = new RectangleF(rx, card.Top, rw, S(14));
            Font headFont = SwimTheme.Ui(6.5f, FontStyle.Bold);
            CellRight(g, SwimLang.T("ΧΡΟΝΟΣ"), headFont, colT, head, SwimTheme.Faint);
            CellRight(g, "M/S", headFont, colV, head, SwimTheme.Faint);
            CellRight(g, SwimLang.T("ΧΕΡ."), headFont, colS, head, SwimTheme.Faint);

            float rowHeight = S(21);
            float rowsTop = card.Top + S(16);
            int capacity = Math.Max(0, (int)((card.Bottom - S(6) - rowsTop) / rowHeight));
            if (rows.Count == 0 || capacity == 0)
                return;

            listArea = new RectangleF(card.Left, rowsTop, card.Width, capacity * rowHeight);

            // (A checkpoint with an official time and no mark is still to mark: its time shows dimmed.)
            int next = rows.FindIndex(r => !r.Marked);
            int first = 0;
            if (splitsManual && next != splitsAnchor)
                splitsManual = false;
            if (rows.Count > capacity)
            {
                // The next checkpoint third from the bottom: the ones done before it, two still to mark after it.
                int anchor = next >= 0 ? next : rows.Count - 1;
                first = Math.Max(0, Math.Min(rows.Count - capacity, anchor - (capacity - Math.Min(3, capacity))));
                if (splitsManual)
                    first = Math.Max(0, Math.Min(rows.Count - capacity, splitsFirst));
                splitsFirst = first;
                DrawScrollMark(g, new RectangleF(card.Left + S(3), rowsTop, card.Width - S(6), capacity * rowHeight), first, capacity, rows.Count);
            }

            Font timeFont = SwimTheme.Display(9.5f);
            Font cellFont = SwimTheme.Ui(8.25f, FontStyle.Regular);
            double? lastT = null;
            for (int i = 0; i < rows.Count; i++)
            {
                SwimRow row = rows[i];
                bool warn = row.T.HasValue && lastT.HasValue && row.T.Value <= lastT.Value + 1e-9;
                if (row.T.HasValue)
                    lastT = row.T.Value;
                if (i < first || i >= first + capacity)
                    continue;

                string id = "row" + row.D.ToString(CultureInfo.InvariantCulture);
                RectangleF r = new RectangleF(rx, rowsTop + (i - first) * rowHeight, rw, rowHeight - S(2));
                if (i == next)
                {
                    // HUD (2.9.0): the next checkpoint amber, with a glowing bar on its left.
                    SwimTheme.FillRounded(g, SwimTheme.NextRow, r, 3);
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(70, SwimTheme.Amber)))
                        g.FillRectangle(glow, r.Left, r.Top + S(2), S(4), r.Height - S(4));
                    using (SolidBrush bar = new SolidBrush(SwimTheme.Amber))
                        g.FillRectangle(bar, r.Left + S(1), r.Top + S(3), S(2), r.Height - S(6));
                }
                else if (hoverId == id && row.Marked)
                {
                    SwimTheme.FillRounded(g, SwimTheme.RaisedHover, r, 3);
                }
                else
                {
                    using (Pen line = new Pen(Color.FromArgb(40, SwimTheme.Accent), 1f))
                        g.DrawLine(line, r.Left + S(4), r.Bottom + S(1), r.Right - S(4), r.Bottom + S(1));
                }

                Color distanceColor = i == next ? SwimTheme.Amber : (row.Marked ? SwimTheme.Text : SwimTheme.Faint);
                Write(g, race.DLabel(row.D) + race.Unit, cellFont, new RectangleF(colD, r.Top, rw * 0.3f, r.Height), distanceColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                CellRight(g, row.T.HasValue ? SwimReference.FormatTime(row.T.Value) : "–", timeFont, colT, r,
                    warn ? SwimTheme.Red : (row.Marked ? Color.White : row.T.HasValue ? SwimTheme.Dim : SwimTheme.Faint));
                if (row.Vel.HasValue)
                    CellRight(g, row.Vel.Value.ToString("0.00", CultureInfo.InvariantCulture), cellFont, colV, r, row.IsFree ? SwimTheme.Text : SwimTheme.Dim);
                if (row.Strokes.HasValue)
                    CellRight(g, row.Strokes.Value.ToString("0.#", CultureInfo.InvariantCulture) + (row.StrokesTyped || row.StrokesConfirmed ? " ✓" : ""), cellFont, colS, r,
                        row.StrokesTyped || row.StrokesConfirmed ? SwimTheme.Green : SwimTheme.Text);

                if (row.Marked)
                {
                    int distance = row.D;
                    string tip = SwimLang.T("Μετάβαση του βίντεο στο πέρασμα των ") + distance.ToString(CultureInfo.InvariantCulture) + race.Unit + "." +
                        (row.Official ? SwimLang.T("\nΟ χρόνος είναι ο επίσημος των αποτελεσμάτων.") +
                            (row.MarkApart && row.MarkT.HasValue ? SwimLang.T("\n⚠ Το σημάδι στο βίντεο είναι στα ") + SwimReference.FormatTime(row.MarkT.Value) +
                                SwimLang.T(": έλεγξε το καρέ ή την εκκίνηση.") : "") : "") +
                        (warn ? SwimLang.T("\n⚠ Ο χρόνος δεν είναι μεγαλύτερος από τον προηγούμενο.") : "");
                    list.Add(new Item { Id = id, Bounds = r, Tip = tip, Click = () => manager.Seek(distance) });
                }
            }
        }

        /// <summary>Last message of the analysis, above the buttons. Returns the new bottom of the free space.</summary>
        private float PaintStatus(Graphics g, List<Item> list, RectangleF area, float top, float bottom)
        {
            string text = manager.LastStatus;
            if (string.IsNullOrEmpty(text))
                return bottom;

            bool warn = manager.LastStatusIsWarning;
            Font font = SwimTheme.Ui(8.25f, FontStyle.Regular);
            float inner = S(10);
            int width = (int)(area.Width - inner - S(8));
            if (width < 40)
                return bottom;

            Size size = TextRenderer.MeasureText(g, text, font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            int line = TextRenderer.MeasureText(g, "Ág", font, Size.Empty, TextFormatFlags.NoPadding).Height;
            float textHeight = Math.Min(size.Height, line * 5);
            float height = textHeight + S(16);
            if (bottom - height < top + S(40))
                return bottom;

            RectangleF card = new RectangleF(area.Left, bottom - height, area.Width, height);
            DrawCard(g, card, warn ? SwimTheme.Warn : SwimTheme.Faint);
            Write(g, text, font, new RectangleF(card.Left + inner, card.Top + S(8), width, textHeight), warn ? SwimTheme.Warn : SwimTheme.Dim,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
            list.Add(new Item { Id = "status", Bounds = card, Tip = text });
            return card.Top - S(8);
        }

        /// <summary>Window of the analysis, sending to the Google Sheet and closing, at the bottom. Returns their top.</summary>
        private float PaintActions(Graphics g, List<Item> list, RectangleF area, SwimRace race)
        {
            RectangleF close = new RectangleF(area.Left, area.Bottom - S(24), area.Width, S(24));
            DrawButton(g, list, "close", close, SwimLang.T("✕  Κλείσιμο ανάλυσης"), null, null, Look.Quiet, false,
                SwimLang.T("Κρύβει τα κουμπιά και το παράθυρο της ανάλυσης (η ανάλυση είναι αποθηκευμένη).\n") +
                SwimLang.T("Εμφανίζονται ξανά με ένα πλήκτρο της ανάλυσης (π.χ. S) ή με το Ctrl+Shift+W."),
                () => manager.CloseAnalysis());

            string sheet = !string.IsNullOrEmpty(race.SheetName) ? " · " + race.SheetName : "";
            string sync = "● " + (manager.SyncMessage ?? "") + sheet;
            RectangleF line = new RectangleF(area.Left + S(4), close.Top - S(6) - S(16), area.Width - S(8), S(16));
            Write(g, sync, SwimTheme.Ui(7.5f, FontStyle.Regular), line, SyncColor(manager.SyncState),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            list.Add(new Item { Id = "sync", Bounds = line, Tip = (manager.SyncMessage ?? "") + sheet });

            bool configured = manager.Settings.IsConfigured;
            RectangleF sendRow = new RectangleF(area.Left, line.Top - S(3) - S(30), area.Width, S(30));
            RectangleF send = new RectangleF(sendRow.Left, sendRow.Top, (sendRow.Width - S(4)) * 0.62f, sendRow.Height);
            DrawButton(g, list, "send", send, SwimLang.T("Αποστολή τώρα"), null, null, Look.Normal, !configured,
                configured ? SwimLang.T("Στέλνει την ανάλυση στο Google Sheet τώρα.") : SwimLang.T("Δεν έχει ρυθμιστεί η σύνδεση με το Google Sheet: καρτέλα «Σύνδεση» του πίνακα."),
                () => manager.SendByUser(false));
            RectangleF pdf = new RectangleF(send.Right + S(4), sendRow.Top, sendRow.Right - send.Right - S(4), sendRow.Height);
            DrawButton(g, list, "pdf", pdf, "PDF", null, null, Look.Normal, !configured,
                configured ? SwimLang.T("Το PDF του report: ανοίγει μόνο του όταν είναι έτοιμο (όπως το «PDF report» του πίνακα).") :
                    SwimLang.T("Δεν έχει ρυθμιστεί η σύνδεση με το Google Sheet: καρτέλα «Σύνδεση» του πίνακα."),
                () => manager.PdfByUser());

            // (2.10.0) The package for the coaches: the PDF, the video with the graphics and the message, then the preview and Smash.
            RectangleF package = new RectangleF(area.Left, send.Top - S(4) - S(30), area.Width, S(30));
            DrawButton(g, list, "package", package, SwimLang.T("📦 Δημιουργία αποστολής"), null, null, Look.Primary, !manager.CanCreatePackage,
                SwimLang.T("Η αποστολή για τους προπονητές: το PDF της αναφοράς, το βίντεο με τα γραφικά (MP4) και το μήνυμα με τα email τους από το KOE App,\n") +
                SwimLang.T("σε φάκελο ανά αγώνα και σύλλογο. Μετά την προεπισκόπηση, OK: ανοίγει το Smash για να τα στείλεις."),
                () => manager.CreatePackage());

            RectangleF panel = new RectangleF(area.Left, package.Top - S(6) - S(34), area.Width, S(34));
            // The key of the window only when the bar is wide enough for it next to the text.
            SwimBarButton panelButton = PanelButton();
            Font badgeFont = SwimTheme.Ui(7f, FontStyle.Bold);
            int needed = TextRenderer.MeasureText(g, panelButton.Text, SwimTheme.Ui(9f, FontStyle.Bold), Size.Empty, TextFormatFlags.NoPadding).Width +
                TextRenderer.MeasureText(g, panelButton.Key, badgeFont, Size.Empty, TextFormatFlags.NoPadding).Width + (int)S(40);
            if (needed > panel.Width)
                panelButton.Key = null;
            DrawButton(g, list, panelButton, panel);

            // The graphics of the analysis on the video on and off (2.9.0, key V): the swimmer and the image alone. Beside it (2.9.1, a
            // race) the look of the graphics: the HUD of the demo or the boards of before; (2.9.9, a training video) the measures of
            // the start or the turn as a HUD (clock, cycles, tempo, glide, the strokes on the water, the card), else the board of before.
            bool graphicsOn = manager.Settings.VideoGraphics;
            RectangleF graphicsRow = new RectangleF(area.Left, panel.Top - S(6) - S(28), area.Width, S(28));
            RectangleF graphics = graphicsRow;
            {
                float split = (graphicsRow.Width - S(4)) * 0.58f;
                graphics = new RectangleF(graphicsRow.Left, graphicsRow.Top, split, graphicsRow.Height);
                RectangleF look = new RectangleF(graphics.Right + S(4), graphicsRow.Top, graphicsRow.Right - graphics.Right - S(4), graphicsRow.Height);
                bool hudOn = manager.Settings.HudLayout;
                string hudTip;
                if (race.IsTraining)
                    hudTip = hudOn ? SwimLang.T("Οι μετρήσεις της εκκίνησης ή της στροφής ως HUD: ρολόι, κύκλοι, συχνότητα, γλίστρημα, οι χεριές πάνω στο νερό\n") +
                                     SwimLang.T("και η κάρτα στο τέλος (από τα σημάδια: «🤖 Αυτόματα» και έλεγχος). Κλικ: το πινακάκι όπως πριν.")
                                   : SwimLang.T("Οι χρόνοι της προσπάθειας σε πινακάκι, όπως πριν. Κλικ: οι μετρήσεις της εκκίνησης ή της στροφής ως HUD.");
                else
                    hudTip = hudOn ? SwimLang.T("Τα γραφικά του αγώνα ως HUD, όπως το demo: πίνακας ανάλυσης αριστερά, περάσματα και καταγραφή δεξιά, χάρτης πισίνας κάτω.\n") +
                                     SwimLang.T("Τα πινακάκια (Δ, γράφημα Δ, τελικός, ταχύτητα) προστίθενται με τα κουτάκια «Στο βίντεο» του πίνακα. Κλικ: τα πινακάκια όπως πριν.")
                                   : SwimLang.T("Τα γραφικά του αγώνα ως πινακάκια, όπως πριν. Κλικ: το HUD, όπως το demo.");
                DrawButton(g, list, "hud", look, hudOn ? "HUD" : SwimLang.T("Πινακάκια"), null, null, hudOn ? Look.Primary : Look.Normal, !graphicsOn,
                    hudTip, () => manager.SetHud(!manager.Settings.HudLayout));
            }

            string graphicsText = race.IsTraining ? SwimLang.T("Γραφικά στο βίντεο") : SwimLang.T("Γραφικά");
            DrawButton(g, list, "graphics", graphics, (graphicsOn ? "◉ " : "○ ") + graphicsText, null,
                KeyOf(PlayerScreenCommands.SwimGraphics), graphicsOn ? Look.Normal : Look.Quiet, false,
                graphicsOn ? SwimLang.T("Κρύβει τα γραφικά της ανάλυσης από το βίντεο (πίνακες, γραφήματα, σύγκριση, τεχνική), και από τις εξαγωγές του βίντεο.")
                           : SwimLang.T("Ξαναδείχνει τα γραφικά της ανάλυσης στο βίντεο."),
                () => manager.SetGraphics(!manager.Settings.VideoGraphics));
            if (race.IsTraining)
                return graphicsRow.Top;

            // Technical view on the video (as the swimming reels) and the swimmer that its label follows.
            RectangleF row = new RectangleF(area.Left, graphicsRow.Top - S(6) - S(28), area.Width, S(28));
            float half = (row.Width - S(4)) / 2;
            RectangleF reel = new RectangleF(row.Left, row.Top, half, row.Height);
            RectangleF follow = new RectangleF(reel.Right + S(4), row.Top, row.Right - reel.Right - S(4), row.Height);
            bool reelOn = manager.Settings.ReelOverlay;
            DrawButton(g, list, "reel", reel, reelOn ? SwimLang.T("✓ Τεχνική") : SwimLang.T("Τεχνική"), null, null, reelOn ? Look.Primary : Look.Normal, false,
                reelOn ? SwimLang.T("Κλείνει την τεχνική ανάλυση στο βίντεο (ξανά ο πίνακας του αγώνα και το γράφημα ταχύτητας).")
                       : SwimLang.T("Τεχνική ανάλυση στο βίντεο, όπως στα reels: χρόνος, χεριές, συχνότητα, απόσταση ανά κύκλο, ταχύτητα,\n") +
                         SwimLang.T("φάση και γράφημα ανά κύκλο. Φαίνεται και στην εξαγωγή βίντεο."),
                () => manager.SetReel(!manager.Settings.ReelOverlay));
            bool picking = manager.PickingTrack;
            string tracked = manager.TrackDescription;
            DrawButton(g, list, "follow", follow, picking ? SwimLang.T("Κλικ…") : SwimLang.T("Ακολούθηση"), null, null, picking ? Look.Primary : Look.Normal, !race.StartTimestamp.HasValue,
                SwimLang.T("Ακολούθηση αθλητή: σε ένα καρέ μετά την έξοδο από το νερό, κλικ στο κεφάλι και μετά στα πόδια του.\n") +
                SwimLang.T("Η ετικέτα με το όνομα ακολουθεί τον αθλητή μέχρι τον τοίχο του μήκους (ένα μήκος κάθε φορά).") +
                (tracked.Length > 0 ? SwimLang.T("\nΑκολουθείται: ") + tracked : ""),
                () => manager.BeginTrackSwimmer());

            // (2.39.1) The label of the athlete on the video on or off, the following kept (the analyst: «κουμπί να βγάζω την ταμπέλα
            // με τον αθλητή άμα θέλω»): on the screen, in the exports and in the video of a package.
            RectangleF labelRow = new RectangleF(area.Left, row.Top - S(6) - S(28), area.Width, S(28));
            bool labelOn = manager.Settings.ReelLabel;
            DrawButton(g, list, "label", labelRow, (labelOn ? "◉ " : "○ ") + SwimLang.T("Ταμπέλα αθλητή"), null, null, labelOn ? Look.Normal : Look.Quiet, false,
                labelOn ? SwimLang.T("Κρύβει την ταμπέλα με το όνομα και τη διαδρομή του αθλητή και τον κύκλο γύρω του, από το βίντεο και τις εξαγωγές.\n") +
                          SwimLang.T("Η ακολούθηση δεν σβήνεται (τη χρειάζεται η σύγκριση με την αναφορά): με ένα κλικ ξαναφαίνεται.")
                        : SwimLang.T("Ξαναδείχνει την ταμπέλα του αθλητή στο βίντεο και στις εξαγωγές."),
                () => manager.SetReelLabel(!manager.Settings.ReelLabel));

            // The check of the proposals of the race (whole race, auto pilot), also from here (since 2026-10-18).
            List<SwimBarButton> checks = RaceCheckButtons(race);
            if (checks.Count == 0)
                return labelRow.Top;

            RectangleF check = new RectangleF(area.Left, labelRow.Top - S(6) - S(28), area.Width, S(28));
            if (checks.Count == 3)
            {
                float third = (check.Width - 2 * S(4)) / 3;
                DrawButton(g, list, checks[0], new RectangleF(check.Left, check.Top, third, check.Height));
                DrawButton(g, list, checks[1], new RectangleF(check.Left + third + S(4), check.Top, third, check.Height));
                DrawButton(g, list, checks[2], new RectangleF(check.Left + 2 * (third + S(4)), check.Top, check.Right - check.Left - 2 * (third + S(4)), check.Height));
            }
            else
            {
                DrawButton(g, list, checks[0], check);
            }

            return check.Top;
        }
        #endregion

        #region Buttons
        /// <summary>Undo of the last mark (at the bottom of the left bar).</summary>
        private SwimBarButton UndoButton()
        {
            return new SwimBarButton
            {
                Id = "undo",
                Text = SwimLang.T("Αναίρεση"),
                Key = KeyOf(PlayerScreenCommands.SwimUndo),
                Look = Look.Danger,
                Tip = SwimLang.T("Αναίρεση του τελευταίου σημαδιού."),
                Click = () => Run(PlayerScreenCommands.SwimUndo)
            };
        }

        /// <summary>The marks of a tab (RaceButtons, TechButtons) with their keys and what they do.</summary>
        private List<SwimBarButton> MarkButtons(SwimRace race, bool tech, int tab, out string title)
        {
            List<Btn> buttons = tech ? TechButtons(race, tab, out title) : RaceButtons(race, tab, out title);
            List<SwimBarButton> list = new List<SwimBarButton>();
            foreach (Btn b in buttons)
            {
                PlayerScreenCommands command = b.Command;
                list.Add(new SwimBarButton
                {
                    Id = b.Id,
                    Text = b.Text,
                    Value = b.Value,
                    Key = b.Action != null ? null : KeyOf(command),
                    Look = b.Primary ? Look.Primary : Look.Normal,
                    Dim = b.Dim,
                    Tip = b.Tip,
                    Click = b.Action ?? (() => Run(command)),
                    Side = b.Measure != SwimPickTarget.None ? MeasureButton(race, b.Measure, b.MeasureWall) : null,
                    Distance = b.Measure != SwimPickTarget.None ? DistanceOf(race, b.Measure, b.MeasureWall) : null,
                    DistanceLabel = b.Measure == SwimPickTarget.EntryHands || b.Measure == SwimPickTarget.TurnEntry
                        ? SwimLang.T("απόσταση εισόδου") : SwimLang.T("απόσταση εξόδου")
                });
            }

            return list;
        }

        /// <summary>
        /// (2.46.0) The distance of the event of a mark of the left bar, for its box (the analyst: «το πλαίσιο χειροκίνητης εισαγωγής των
        /// μέτρων εξόδου ... και στην πλαϊνή στήλη»): as the list of the events on the right has it (SwimBarEvents), the same value.
        /// </summary>
        private static SwimBarEvent DistanceOf(SwimRace race, SwimPickTarget target, int wall)
        {
            SwimBarEvent e = new SwimBarEvent { Id = "bard:" + target + ":" + wall.ToString(CultureInfo.InvariantCulture), Wall = wall };
            SwimTurnManual turn = wall > 0 ? race.GetTurn(wall, false) : null;
            switch (target)
            {
                case SwimPickTarget.EntryHands:
                    e.Distance = SwimBarDistance.EntryHands;
                    e.DistanceValue = race.EntryDistance();
                    e.Seed = SwimBarEvents.SeedEntry;
                    break;
                case SwimPickTarget.StartBreakout:
                    // The breakout typed or measured, else the distance under the water (≈ the estimate from the times).
                    e.Distance = SwimBarDistance.StartBreakout;
                    e.DistanceValue = race.BreakoutDist ?? race.UnderwaterDist;
                    e.DistanceEstimated = !race.BreakoutDist.HasValue && race.UnderwaterDist.HasValue && race.UnderwaterEstimated;
                    e.Seed = SwimBarEvents.SeedBreakout;
                    break;
                case SwimPickTarget.TurnEntry:
                    e.Distance = SwimBarDistance.TurnEntry;
                    e.DistanceValue = turn != null ? turn.EntryDist : null;
                    e.Seed = SwimBarEvents.SeedEntry;
                    break;
                case SwimPickTarget.TurnUnderwater:
                    e.Distance = SwimBarDistance.TurnBreakout;
                    e.DistanceValue = turn != null ? turn.UnderwaterDist : null;
                    e.DistanceEstimated = turn != null && turn.UnderwaterEstimated && turn.UnderwaterDist.HasValue;
                    // After an exchange the leg starts as the race (from the block): the usual distance of the start.
                    e.Seed = SwimRelay.ExchangeAt(race, wall) > 0 ? SwimBarEvents.SeedBreakout : SwimBarEvents.SeedTurnBreakout;
                    break;
                default:
                    return null;
            }

            return e;
        }

        /// <summary>
        /// (2.39.1) The 📍 beside a mark of the left bar (the analyst: «το κουμπί των μετρήσεων στα πλαϊνά κουμπιά», for the entry of the
        /// hands and the breakout of the start and of a turn): the distance of its event measured with a click on the video, as «📍
        /// Μέτρηση» of the window (BeginMeasure: the video to the frame of the event, a calibration first when there is none, a second
        /// press cancels). Under the pin the distance now: measured, ≈ the estimate from the times, – none.
        /// </summary>
        private SwimBarButton MeasureButton(SwimRace race, SwimPickTarget target, int wall)
        {
            double? value;
            bool estimated;
            string what;
            switch (target)
            {
                case SwimPickTarget.EntryHands:
                    // (2.41.0) The entry of the head (the hands' in an analysis marked so before 2.41.0, until the head is measured).
                    value = race.EntryDistance();
                    estimated = false;
                    what = SwimLang.T("📍 Απόσταση εισόδου του κεφαλιού από τον τοίχο εκκίνησης: κλικ εδώ και μετά κλικ στο κεφάλι στο βίντεο (στο καρέ της εισόδου).");
                    break;
                case SwimPickTarget.StartBreakout:
                    // As the bar of the events: the breakout typed or measured, else the distance under the water (≈ the estimate).
                    value = race.BreakoutDist ?? race.UnderwaterDist;
                    estimated = !race.BreakoutDist.HasValue && race.UnderwaterDist.HasValue && race.UnderwaterEstimated;
                    what = SwimLang.T("📍 Απόσταση εξόδου (κεφάλι) από τον τοίχο εκκίνησης: κλικ εδώ και μετά κλικ στο κεφάλι στο βίντεο (στο καρέ της εξόδου).");
                    break;
                case SwimPickTarget.TurnEntry:
                {
                    // (2.46.0) A relay: the entry of the next swimmer after the exchange, from its wall.
                    SwimTurnManual exchange = race.GetTurn(wall, false);
                    value = exchange != null ? exchange.EntryDist : null;
                    estimated = false;
                    what = string.Format(CultureInfo.InvariantCulture,
                        SwimLang.T("📍 Απόσταση εισόδου (κεφάλι) από τον τοίχο της αλλαγής {0}{1}: κλικ εδώ και μετά κλικ στο κεφάλι στο βίντεο (στο καρέ της εισόδου)."),
                        wall, race.Unit);
                    break;
                }
                default:
                    SwimTurnManual turn = null;
                    if (race.Turns != null)
                        race.Turns.TryGetValue(wall, out turn);
                    value = turn != null ? turn.UnderwaterDist : null;
                    estimated = turn != null && turn.UnderwaterEstimated && turn.UnderwaterDist.HasValue;
                    what = string.Format(CultureInfo.InvariantCulture,
                        SwimLang.T("📍 Απόσταση εξόδου (κεφάλι) από τον τοίχο της στροφής {0}{1}: κλικ εδώ και μετά κλικ στο κεφάλι στο βίντεο (στο καρέ της εξόδου)."),
                        wall, race.Unit);
                    break;
            }

            bool picking = (manager.PickTarget == target || (manager.PickTarget == SwimPickTarget.Calibration && manager.PendingMeasure == target))
                && ((target != SwimPickTarget.TurnUnderwater && target != SwimPickTarget.TurnEntry) || manager.PendingWall == wall);
            bool known = value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value);
            string unit = race.IsYards ? "yd" : SwimLang.T("μ.");
            string now = known
                ? SwimLang.T("\nΤώρα: ") + (estimated ? "≈" : "") + SwimDecimalBox.Format(value) + " " + unit +
                    (estimated ? SwimLang.T(" (εκτίμηση από τους χρόνους, όχι μέτρηση).") : ".")
                : SwimLang.T("\nΔεν έχει μετρηθεί ακόμα.");
            string shown = !known ? "–" : estimated ? "≈" + value.Value.ToString("0.0", CultureInfo.InvariantCulture) : SwimDecimalBox.Format(value);
            return new SwimBarButton
            {
                Id = "measure-" + (target == SwimPickTarget.EntryHands ? "entry" : target == SwimPickTarget.StartBreakout ? "breakout" :
                    target == SwimPickTarget.TurnEntry ? "legentry" : "turn"),
                Text = "📍",
                Value = picking ? SwimLang.T("κλικ…") : shown,
                Look = picking ? Look.Primary : Look.Normal,
                Tip = what + SwimLang.T(" Χωρίς βαθμονόμηση, ζητείται πρώτα. Δεύτερο πάτημα ή Esc: ακύρωση.") + now,
                Click = () => manager.BeginMeasure(target, wall)
            };
        }

        /// <summary>A mark of the bar with the 📍 of the distance of its event beside it.</summary>
        private static Btn Measured(Btn b, SwimPickTarget target, int wall)
        {
            b.Measure = target;
            b.MeasureWall = wall;
            return b;
        }

        /// <summary>Technical analysis: the skeleton of the swimmer (one click), its angles at the frame, its deletion.</summary>
        private List<SwimBarButton> SkeletonButtons()
        {
            bool picking = manager.PickTarget == SwimPickTarget.Skeleton;
            bool none = manager.SkeletonDescription.Length == 0;
            return new List<SwimBarButton>
            {
                new SwimBarButton
                {
                    Id = "skeleton",
                    Text = picking ? SwimLang.T("Κλικ…") : SwimLang.T("Σκελετός"),
                    Look = picking ? Look.Primary : Look.Normal,
                    Dim = manager.SkeletonRunning,
                    Tip = SwimLang.T("Σκελετός του αθλητή: κλικ πάνω του σε ένα καθαρό καρέ. Το βίντεο διαβάζεται από εκεί, όσο φαίνεται,\n") +
                        SwimLang.T("και ο σκελετός σχεδιάζεται με τις γωνίες γονάτου, ισχίου και αγκώνα."),
                    Click = () => manager.BeginSkeleton()
                },
                new SwimBarButton
                {
                    Id = "skeleton-angles",
                    Text = SwimLang.T("Γωνίες"),
                    Dim = none,
                    Tip = SwimLang.T("Οι γωνίες του σκελετού σε αυτό το καρέ μπαίνουν στην ανάλυση (γόνατο, ισχίο, αγκώνας, ώμος)."),
                    Click = () => manager.AddSkeletonAngles()
                },
                new SwimBarButton
                {
                    Id = "skeleton-delete",
                    Text = "✕",
                    Dim = none,
                    Tip = SwimLang.T("Διαγραφή του σκελετού αυτού του σημείου του βίντεο"),
                    Click = () => manager.DeleteSkeleton()
                }
            };
        }

        /// <summary>(2.9.9) The technique autopilot of a training video (the button of the panel's tools).</summary>
        private SwimBarButton TechPilotButton()
        {
            return new SwimBarButton
            {
                Id = "tech-pilot",
                Text = SwimLang.T("🤖 Αυτόματα"),
                Look = Look.Primary,
                Dim = manager.SkeletonRunning,
                Tip = SwimLang.T("Η εκκίνηση ή η στροφή διαβάζεται μόνη της (υποβρύχια πλάγια κάμερα): τα γεγονότα και κάθε χεριά προτείνονται για έλεγχο.\n") +
                    SwimLang.T("Εκκίνηση: με το σήμα G μαρκαρισμένο. Με το βίντεο της εξωτερικής κάμερας στον ίδιο φάκελο: το κεφάλι στα 5 μ."),
                Click = () => manager.RunTechPilot()
            };
        }

        /// <summary>
        /// Technical analysis: the automatic proposals, checked one by one (✓ ✕ Τέλος while it runs), the check of the ones that wait
        /// and their deletion, or proposals made from the skeleton.
        /// </summary>
        private List<SwimBarButton> ProposalButtons()
        {
            List<SwimBarButton> list = new List<SwimBarButton>();
            int pending = manager.Race != null ? manager.Race.Proposals.Count : 0;
            if (manager.Reviewing)
            {
                list.Add(new SwimBarButton
                {
                    Id = "proposal-right",
                    Text = SwimLang.T("✓ Σωστό"),
                    Look = Look.Primary,
                    Tip = SwimLang.T("Η πρόταση μπαίνει ως σημάδι στο καρέ που βλέπεις (Enter). Με τα βελάκια μετακινείς πρώτα το καρέ αν χρειάζεται."),
                    Click = () => manager.AcceptCurrentProposal()
                });
                list.Add(new SwimBarButton
                {
                    Id = "proposal-wrong",
                    Text = SwimLang.T("✕ Λάθος"),
                    Tip = SwimLang.T("Δεν υπάρχει τέτοιο γεγονός εδώ (Delete)."),
                    Click = () => manager.RejectCurrentProposal()
                });
                list.Add(new SwimBarButton
                {
                    Id = "proposal-end",
                    Text = SwimLang.T("Τέλος"),
                    Tip = SwimLang.T("Τέλος του ελέγχου (Esc): οι υπόλοιπες προτάσεις περιμένουν."),
                    Click = () => manager.EndReview()
                });
            }
            else if (pending > 0)
            {
                list.Add(new SwimBarButton
                {
                    Id = "proposal-review",
                    Text = SwimLang.T("✨ Έλεγχος ") + pending,
                    Look = Look.Primary,
                    Tip = SwimLang.T("Οι προτάσεις μία μία: Enter σωστό, ←/→ και Enter διόρθωση, Delete λάθος, Esc τέλος."),
                    Click = () => manager.BeginReview()
                });
                list.Add(new SwimBarButton
                {
                    Id = "proposal-delete",
                    Text = "✕",
                    Tip = SwimLang.T("Διαγραφή των προτάσεων που περιμένουν"),
                    Click = () => manager.DeleteProposals()
                });
            }
            else
            {
                list.Add(new SwimBarButton
                {
                    Id = "proposal-make",
                    Text = SwimLang.T("✨ Προτάσεις"),
                    Dim = manager.SkeletonDescription.Length == 0 || manager.SkeletonRunning,
                    Tip = SwimLang.T("Προτάσεις από τον σκελετό: πρώτη κίνηση, χέρια, πόδια, είσοδος, δελφινισμοί, έξοδος, στροφή."),
                    Click = () => manager.ProposeHere()
                });
            }

            return list;
        }

        /// <summary>
        /// Automatic strokes: choose the swimmer again (the short text for a narrow place), go from stroke to stroke, delete the stroke
        /// of the frame.
        /// </summary>
        private List<SwimBarButton> AutoStrokeButtons(bool shortText)
        {
            bool pickingStrokes = manager.PickingStrokes && !manager.PickingTrack;
            string pickText = shortText ? (pickingStrokes ? SwimLang.T("Κλικ…") : SwimLang.T("Αθλητής"))
                                        : (pickingStrokes ? SwimLang.T("Κλικ στον αθλητή…") : SwimLang.T("Επιλογή αθλητή"));
            return new List<SwimBarButton>
            {
                new SwimBarButton
                {
                    Id = "auto-pick",
                    Text = pickText,
                    Tip = SwimLang.T("Αυτόματες χεριές: κλικ στο κεφάλι και στα πόδια του αθλητή σε αυτό το καρέ.\nΟι χεριές μετριούνται σε κάθε πέρασμα μέχρι τον τοίχο."),
                    Click = () => manager.BeginAutoStrokes()
                },
                new SwimBarButton { Id = "auto-prev", Text = "◀", Tip = SwimLang.T("Προηγούμενη χεριά"), Click = () => manager.SeekStroke(-1), Repeat = true },
                new SwimBarButton { Id = "auto-next", Text = "▶", Tip = SwimLang.T("Επόμενη χεριά"), Click = () => manager.SeekStroke(1), Repeat = true },
                new SwimBarButton
                {
                    Id = "auto-delete",
                    Text = "✕",
                    Tip = SwimLang.T("Διαγραφή της χεριάς σε αυτό το καρέ (C για να την ξαναβάλεις)"),
                    Click = () => manager.DeleteStrokeHere()
                }
            };
        }

        /// <summary>
        /// The check of the proposals of the race (whole race, auto pilot): ✓ ✕ Τέλος while it runs, else the check of the ones that wait
        /// (none without proposals).
        /// </summary>
        private List<SwimBarButton> RaceCheckButtons(SwimRace race)
        {
            List<SwimBarButton> list = new List<SwimBarButton>();
            int pending = race.Proposals.Count;
            if (manager.Reviewing)
            {
                list.Add(new SwimBarButton
                {
                    Id = "race-right",
                    Text = SwimLang.T("✓ Σωστό"),
                    Look = Look.Primary,
                    Tip = SwimLang.T("Η πρόταση μπαίνει ως σημάδι στο καρέ που βλέπεις (Enter). Με τα βελάκια μετακινείς πρώτα το καρέ αν χρειάζεται."),
                    Click = () => manager.AcceptCurrentProposal()
                });
                list.Add(new SwimBarButton
                {
                    Id = "race-wrong",
                    Text = SwimLang.T("✕ Λάθος"),
                    Tip = SwimLang.T("Δεν υπάρχει τέτοιο γεγονός εδώ (Delete)."),
                    Click = () => manager.RejectCurrentProposal()
                });
                list.Add(new SwimBarButton
                {
                    Id = "race-end",
                    Text = SwimLang.T("Τέλος"),
                    Tip = SwimLang.T("Τέλος του ελέγχου (Esc): οι υπόλοιπες προτάσεις περιμένουν."),
                    Click = () => manager.EndReview()
                });
            }
            else if (pending > 0)
            {
                int doubtful = manager.PilotDoubtful;
                list.Add(new SwimBarButton
                {
                    Id = "race-review",
                    Text = SwimLang.T("✨ Έλεγχος ") + pending.ToString(CultureInfo.InvariantCulture) +
                        (doubtful > 0 ? "  ·  ⚠ " + doubtful.ToString(CultureInfo.InvariantCulture) : ""),
                    Look = Look.Primary,
                    Tip = SwimLang.T("Οι προτάσεις μία μία στο βίντεο: Enter σωστό, ←/→ και Enter διόρθωση, Delete λάθος, Esc τέλος. Από τις απαντήσεις σου μαθαίνει.") +
                        (doubtful > 0 ? SwimLang.T("\nΠρώτα τα αβέβαια του αυτόματου πιλότου (⚠: κάτω από 50%).") : ""),
                    Click = () =>
                    {
                        if (manager.PilotDoubtful > 0)
                            manager.BeginPilotReview();
                        else
                            manager.BeginReview();
                    }
                });
            }

            return list;
        }

        /// <summary>The window of the analysis, opened or closed (its key also in the tip, the badge may not fit).</summary>
        private SwimBarButton PanelButton()
        {
            bool open = manager.PanelOpen;
            string key = KeyOf(PlayerScreenCommands.SwimShowPanel);
            return new SwimBarButton
            {
                Id = "panel",
                Text = open ? SwimLang.T("Κλείσιμο πίνακα") : SwimLang.T("Πίνακας ανάλυσης"),
                Key = key,
                Look = Look.Primary,
                Tip = (open ? SwimLang.T("Κλείνει το παράθυρο της ανάλυσης· τα κουμπιά μένουν εδώ.")
                            : SwimLang.T("Ανοίγει το παράθυρο της ανάλυσης: στοιχεία αγώνα, πίνακας περασμάτων, σύγκριση, report και σύνδεση.")) +
                    (string.IsNullOrEmpty(key) ? "" : " (" + key + ")"),
                Click = () => manager.TogglePanel()
            };
        }

        /// <summary>The tab shown: the phase of the video, or the one chosen with the mouse until the video is in another phase.</summary>
        private int ShownTab(bool tech, out int automatic)
        {
            string[] names = tech ? techTabs : raceTabs;
            automatic = tech ? AutomaticTechTab() : AutomaticRaceTab();
            if (manualTab >= 0 && (manualFrom != automatic || manualTab >= names.Length))
                manualTab = -1;
            return manualTab >= 0 ? manualTab : automatic;
        }

        /// <summary>
        /// The buttons of the bars now, without their places, for the round button of the full screen (SwimHudDial): the marks of the
        /// phase shown, their tools (the skeleton and its proposals, or the automatic strokes), the check of the proposals of the race,
        /// undo and the window of the analysis. Asked of a left bar (its phase).
        /// </summary>
        internal List<SwimBarButton> DialButtons()
        {
            List<SwimBarButton> list = new List<SwimBarButton>();
            SwimRace race = manager.Race;
            if (race == null)
                return list;

            bool tech = race.IsTraining || manager.TechnicalView;
            int automatic;
            int tab = ShownTab(tech, out automatic);
            string title;
            list.AddRange(MarkButtons(race, tech, tab, out title));
            if (tech)
            {
                list.AddRange(SkeletonButtons());
                list.AddRange(ProposalButtons());
                if (race.IsTraining && !manager.Reviewing)
                    list.Add(TechPilotButton());
            }
            else
            {
                if (manager.Settings.AutoStrokes && tab <= 2)
                    list.AddRange(AutoStrokeButtons(true));
                list.AddRange(RaceCheckButtons(race));
            }

            list.Add(UndoButton());
            list.Add(PanelButton());
            return list;
        }

        /// <summary>
        /// For the round button of the full screen: the phase shown (the short name of its tab) and, on a click, the next one (as the
        /// tabs of the bar: until the video is in another phase).
        /// </summary>
        internal SwimBarButton DialPhaseButton()
        {
            SwimRace race = manager.Race;
            bool tech = race != null && (race.IsTraining || manager.TechnicalView);
            string[] names = tech ? techTabs : raceTabs;
            string[] tips = tech ? techTabTips : raceTabTips;
            int automatic;
            int tab = ShownTab(tech, out automatic);
            int next = (tab + 1) % names.Length;
            return new SwimBarButton
            {
                Id = "phase",
                Text = names[tab],
                Look = tab == automatic ? Look.Normal : Look.Primary,
                Tip = tips[tab] + (tab == automatic ? SwimLang.T(" (η φάση του βίντεο)") : "") + SwimLang.T("\nΚλικ: ") + tips[next] + ".",
                Click = () => ChooseTab(next, automatic),
                Repeat = true
            };
        }
        #endregion

        #region Contents
        /// <summary>
        /// (2.46.0) The race time now: of the video, else (a picture of the CI, no video) the one given for it.
        /// </summary>
        private double? NowTime
        {
            get { return manager.CurrentRaceTime ?? PreviewTime; }
        }

        private int AutomaticRaceTab()
        {
            // (2.46.0) A relay: from the touch of an exchange to the first checkpoint after it, the start of the next leg.
            if (manager.RelayStartLegAt(NowTime) > 0)
                return 0;

            switch (manager.CurrentPhase)
            {
                case SwimPhase.Start: return 0;
                case SwimPhase.Swim: return 1;
                case SwimPhase.Turn: return 2;
                default: return 3;
            }
        }

        private int AutomaticTechTab()
        {
            SwimTechPhase phase = manager.CurrentTechPhase;
            return phase != null && phase.Kind == SwimPhaseKind.Turn ? 1 : 0;
        }

        /// <summary>The marks of a phase of the race, as in the tabs of the window, and the checkpoint at the end.</summary>
        private List<Btn> RaceButtons(SwimRace race, int tab, out string title)
        {
            SwimComputed c = manager.Computed;
            List<Btn> list = new List<Btn>();
            // (2.46.0) A relay, the video in leg 2–4: its start (the analyst: «όταν αλλάζει ο αθλητής να ξεκινάει από την αρχή η ανάλυση»).
            int leg = tab == 0 && race == manager.Race ? manager.RelayLegAt(NowTime) : 0;
            if (leg >= 2 && c != null)
            {
                LegStartButtons(race, c, leg, list, out title);
                list.Add(SplitButton(race));
                return list;
            }

            switch (tab)
            {
                case 0:
                    title = SwimLang.T("ΕΚΚΙΝΗΣΗ");
                    list.Add(B("start", PlayerScreenCommands.SwimStart, SwimLang.T("Εκκίνηση"), race.StartTimestamp.HasValue ? (race.PilotStart ? "✈?" : "✓") : null,
                        SwimLang.T("Στο καρέ του σήματος εκκίνησης (φως, καπνός, ήχος): εκεί γίνεται t = 0.") +
                        (race.PilotStart ? SwimLang.T("\n✈ Την έβαλε ο αυτόματος πιλότος: έλεγξέ τη (Enter στον «Έλεγχο», ή G στο σωστό καρέ).") : "")));
                    list.Add(new Btn
                    {
                        Id = "start-light",
                        Text = SwimLang.T("💡 Εκκίνηση από το φως"),
                        Dim = manager.StartLightRunning,
                        Tip = SwimLang.T("Αυτόματα: το καρέ που ανάβουν τα φώτα εκκίνησης, για έλεγχο (Enter σωστό, Delete λάθος)."),
                        Action = () => manager.FindStartLight()
                    });
                    list.Add(PilotButton());
                    list.Add(B("reaction", PlayerScreenCommands.SwimReaction, SwimLang.T("Αντίδραση"), Seconds(c.ReactionTime),
                        SwimLang.T("Η πρώτη κίνηση του αθλητή μετά το σήμα (όχι ο επίσημος χρόνος αντίδρασης).")));
                    list.Add(B("block", PlayerScreenCommands.SwimFeetOff, SwimLang.T("Αποδέσμευση"), Seconds(c.BlockTime),
                        SwimLang.T("Τα πόδια φεύγουν από τον βατήρα: αντιστοιχεί στον επίσημο χρόνο αντίδρασης.")));
                    // (2.41.0) The entry of the head (an analysis marked with the hands says so until the head is marked).
                    list.Add(Measured(race.HeadEntry()
                        ? B("entry", PlayerScreenCommands.SwimEntry, SwimLang.T("Είσοδος κεφαλιού"), Seconds(c.EntryTime), SwimLang.T("Το κεφάλι μπαίνει στο νερό."))
                        : B("entry", PlayerScreenCommands.SwimEntry, SwimLang.T("Είσοδος χεριών"), Seconds(c.EntryTime),
                            SwimLang.T("Παλιά ανάλυση: η είσοδος των χεριών. E στο καρέ που μπαίνει το κεφάλι: περνά στην είσοδο του κεφαλιού.")),
                        SwimPickTarget.EntryHands, 0));
                    list.Add(B("kick", PlayerScreenCommands.SwimKick, SwimLang.T("Δελφινισμός"), Count(c.StartKicks),
                        SwimLang.T("Κάθε υποβρύχιος δελφινισμός.")));
                    list.Add(Measured(B("breakout", PlayerScreenCommands.SwimBreakout, SwimLang.T("Έξοδος"), Seconds(c.StartUnderwaterTime),
                        SwimLang.T("Το κεφάλι βγαίνει από το νερό.")), SwimPickTarget.StartBreakout, 0));
                    list.Add(B("stroke", PlayerScreenCommands.SwimStroke, SwimLang.T("Χεριά"), null, StrokeTip));
                    break;
                case 1:
                    title = SwimLang.T("ΚΟΛΥΜΒΗΣΗ");
                    list.Add(B("stroke", PlayerScreenCommands.SwimStroke, SwimLang.T("Χεριά"), null, StrokeTip));
                    list.Add(new Btn
                    {
                        Id = "auto-race",
                        Text = manager.PickingTrack ? SwimLang.T("Κλικ κεφάλι, πόδια…") : SwimLang.T("🤖 Όλος ο αγώνας"),
                        Dim = manager.AutoStrokesRunning,
                        Tip = SwimLang.T("Αυτόματη ανάλυση όλου του αγώνα: κλικ στο κεφάλι και στα πόδια του αθλητή μετά την έξοδο από το νερό.\n") +
                            SwimLang.T("Ακολουθείται σε όλα τα μήκη και προτείνονται τα περάσματα (15/25/35/45 και οι τοίχοι) για έλεγχο\n") +
                            SwimLang.T("(Enter σωστό, ←/→ και Enter διόρθωση, Delete λάθος)."),
                        Action = () => manager.BeginAutoRace()
                    });
                    list.Add(PilotButton());
                    break;
                case 2:
                    int wall = manager.CurrentTurnWall;
                    title = wall > 0 ? SwimLang.T("ΣΤΡΟΦΗ ") + wall.ToString(CultureInfo.InvariantCulture) + race.Unit.ToUpperInvariant() : SwimLang.T("ΣΤΡΟΦΗ");
                    SwimTurnComputed turn = c.Turns.FirstOrDefault(t => t.Wall == wall);
                    // (2.40.0, the analyst's request) The last stroke before the wall first, as the turn goes (as row 1 of the panel's turn): a
                    // stroke (C) like «Χεριά» below; its figure the time from it to the wall.
                    list.Add(B("last-stroke", PlayerScreenCommands.SwimStroke, SwimLang.T("Τελ. χεριά"), turn != null ? Seconds(turn.LastStrokeGap) : null,
                        SwimLang.T("Η τελευταία χεριά πριν τον τοίχο (C), στο καρέ που μπαίνει το χέρι: ο αριθμός είναι ο χρόνος από αυτήν ως τον τοίχο.")));
                    list.Add(B("pushoff", PlayerScreenCommands.SwimFeetOff, SwimLang.T("Αποκόλληση"), turn != null ? Seconds(turn.TurnTime) : null,
                        SwimLang.T("Τα πόδια φεύγουν από τον τοίχο.")));
                    list.Add(B("kick", PlayerScreenCommands.SwimKick, SwimLang.T("Δελφινισμός"), turn != null ? Count(turn.Kicks) : null,
                        SwimLang.T("Κάθε υποβρύχιος δελφινισμός.")));
                    Btn turnOut = B("breakout", PlayerScreenCommands.SwimBreakout, SwimLang.T("Έξοδος"), turn != null ? Seconds(turn.UnderwaterTime) : null,
                        SwimLang.T("Το κεφάλι βγαίνει από το νερό."));
                    // (2.39.2) The 📍 also with the video before the first wall (the analyst looked at the tab of the turn from the start and
                    // did not see it): the first turn then; its press takes the video to the breakout of that turn.
                    int measureWall = wall > 0 ? wall : manager.TurnWalls.FirstOrDefault();
                    list.Add(measureWall > 0 ? Measured(turnOut, SwimPickTarget.TurnUnderwater, measureWall) : turnOut);
                    list.Add(B("stroke", PlayerScreenCommands.SwimStroke, SwimLang.T("Χεριά"), null, StrokeTip));
                    break;
                default:
                    title = SwimLang.T("ΤΕΡΜΑΤΙΣΜΟΣ");
                    list.Add(B("stroke", PlayerScreenCommands.SwimStroke, SwimLang.T("Χεριά"), null, SwimLang.T("Οι χεριές μέχρι την τελευταία πριν τον τερματισμό.")));
                    break;
            }

            list.Add(SplitButton(race));
            return list;
        }

        /// <summary>
        /// (2.46.0) The start of leg 2–4 of a relay, as the start of the race: its signal (the touch of the swimmer before, the official
        /// time where given), the feet off the block (the time of the exchange), the entry of the head, the kicks, the breakout (with
        /// their distances from the wall of the exchange), the strokes; their figures from the touch (the leg from 0).
        /// </summary>
        private void LegStartButtons(SwimRace race, SwimComputed c, int leg, List<Btn> list, out string title)
        {
            int wall = manager.RelayLegWall(leg);
            title = string.Format(CultureInfo.InvariantCulture, SwimLang.T("ΣΚΕΛΟΣ {0} · ΕΚΚΙΝΗΣΗ"), leg);
            SwimTurnComputed x = c.Turns != null ? c.Turns.FirstOrDefault(t => t.Wall == wall) : null;
            SwimRow row = c.Rows != null ? c.Rows.FirstOrDefault(r => r.D == wall) : null;
            string w = wall.ToString(CultureInfo.InvariantCulture) + race.Unit;
            bool touched = x != null && x.Touch.HasValue;
            string signal = touched ? FormatSeconds(x.Touch.Value) + (row != null && row.Official ? SwimLang.T(" επίσ.") : "") : null;
            list.Add(new Btn
            {
                Id = "leg-signal",
                Text = SwimLang.T("Σήμα = επαφή ") + w,
                Value = signal,
                Dim = !touched,
                Tip = touched
                    ? string.Format(CultureInfo.InvariantCulture, SwimLang.T("Η εκκίνηση του σκέλους {0}: η επαφή του προηγούμενου στα {1}"), leg, w) +
                      (row != null && row.Official ? SwimLang.T(" (ο επίσημος χρόνος)") : SwimLang.T(" (το S σου)")) +
                      SwimLang.T(". Από εκεί μετράνε οι χρόνοι του σκέλους. Κλικ: το βίντεο στην επαφή.")
                    : string.Format(CultureInfo.InvariantCulture, SwimLang.T("Η εκκίνηση του σκέλους {0} είναι η επαφή του προηγούμενου στα {1}: S εκεί, ή ο επίσημος χρόνος στα αποτελέσματα."), leg, w),
                Action = () => manager.Seek(wall)
            });

            string exchange = x != null && x.TurnTime.HasValue ? SwimRelay.Signed(x.TurnTime.Value) : null;
            list.Add(B("block", PlayerScreenCommands.SwimFeetOff, SwimLang.T("Αποδέσμευση · αλλαγή"), exchange,
                SwimLang.T("Τα πόδια του επόμενου φεύγουν από τον βατήρα: ο χρόνος της αλλαγής από την επαφή (επιτρέπεται ως −0.03, ζώνη 0.10–0.20).") +
                (x != null && x.TurnTime.HasValue ? "\n" + SwimRelay.Verdict(x.TurnTime.Value) + "." : "")));
            list.Add(Measured(B("entry", PlayerScreenCommands.SwimEntry, SwimLang.T("Είσοδος κεφαλιού"), x != null ? Seconds(x.LegTime(x.Entry)) : null,
                SwimLang.T("Το κεφάλι μπαίνει στο νερό (χρόνος από την επαφή).") +
                (x != null && x.FlightTime.HasValue ? SwimLang.T("\nΠτήση: ") + FormatSeconds(x.FlightTime.Value) + " s." : "")), SwimPickTarget.TurnEntry, wall));
            list.Add(B("kick", PlayerScreenCommands.SwimKick, SwimLang.T("Δελφινισμός"), x != null ? Count(x.Kicks) : null,
                SwimLang.T("Κάθε υποβρύχιος δελφινισμός.")));
            list.Add(Measured(B("breakout", PlayerScreenCommands.SwimBreakout, SwimLang.T("Έξοδος"), x != null ? Seconds(x.LegTime(x.Breakout)) : null,
                SwimLang.T("Το κεφάλι βγαίνει από το νερό (χρόνος από την επαφή).")), SwimPickTarget.TurnUnderwater, wall));
            list.Add(B("stroke", PlayerScreenCommands.SwimStroke, SwimLang.T("Χεριά"), null, StrokeTip));
        }

        private static string FormatSeconds(double t)
        {
            return t >= 60 ? SwimReference.FormatTime(t) : (t < 0 ? "−" : "") + Math.Abs(t).ToString("0.00", CultureInfo.InvariantCulture);
        }

        /// <summary>The auto pilot: the whole analysis of the race without the analyst, then the PDF (since 2026-10-18).</summary>
        private Btn PilotButton()
        {
            string waiting = manager.PilotWaiting;
            return new Btn
            {
                Id = "auto-pilot",
                Text = waiting.Length > 0 ? "✈ " + waiting : SwimLang.T("✈ Αυτόματος πιλότος"),
                Primary = waiting.Length > 0,
                Dim = manager.AutoStrokesRunning || manager.StartLightRunning,
                Tip = SwimLang.T("Όλη η ανάλυση του αγώνα μόνη της: η εκκίνηση από το φως ή τον ήχο, ο αθλητής που ακολουθεί η κάμερα, όλα τα μήκη\n") +
                    SwimLang.T("(περάσματα, τοίχοι, έξοδοι από το νερό, χεριές) και στο τέλος το PDF. Ρωτά μόνο όταν δεν είναι σίγουρος (εκκίνηση, αθλητής).\n") +
                    SwimLang.T("Ό,τι έβαλε περιμένει στον «✨ Έλεγχο»: Enter σωστό, ←/→ και Enter διόρθωση, Delete λάθος. Από τις απαντήσεις σου\n") +
                    SwimLang.T("μαθαίνει· ό,τι δεν ελέγξεις δεν διδάσκει."),
                Action = () => manager.RunAutoPilot()
            };
        }

        /// <summary>The checkpoint button says which checkpoint the next press marks at this frame (2.9.5: or moves, SplitTargetAt).</summary>
        private Btn SplitButton(SwimRace race)
        {
            bool move = false;
            long? now = race == manager.Race ? manager.CurrentVideoTimestamp : null;
            int next = now.HasValue ? manager.SplitTargetAt(now.Value, out move) : race.NextCheckpoint();
            // (2.49.0) In a pool in yards the «15» of a length at the 15 m mark: «16.4yd».
            string distance = race.DLabel(next) + race.Unit;
            Btn b = new Btn { Id = "split", Command = PlayerScreenCommands.SwimSplit, Primary = next >= 0, Dim = next < 0 };
            if (next < 0)
            {
                b.Text = SwimLang.T("Όλα τα περάσματα ✓");
                b.Tip = SwimLang.T("Όλα τα σημεία ελέγχου έχουν χρόνο. Για να αλλάξεις έναν: κλικ στη γραμμή του (το βίντεο πάει εκεί), το σωστό καρέ με ← → και «Πέρασμα» (S).");
            }
            else if (move)
            {
                // (2.9.5) A checkpoint with a time already (also one of the auto pilot): it moves to this frame.
                b.Text = SwimLang.T("Αλλαγή ") + distance;
                b.Tip = SwimLang.T("Ο χρόνος των ") + distance + SwimLang.T(" μετακινείται σε αυτό το καρέ (Backspace: η προηγούμενη τιμή). Για άλλο σημείο: κλικ στη γραμμή του στα περάσματα.");
            }
            else if (next >= race.Distance)
            {
                b.Text = SwimLang.T("Τερματισμός");
                b.Tip = SwimLang.T("Το χέρι ακουμπά τον τοίχο του τερματισμού (") + distance + ").";
            }
            else if (SwimCalculator.IsWall(next, manager.PoolLength))
            {
                b.Text = SwimLang.T("Επαφή ") + distance;
                b.Tip = SwimLang.T("Επαφή με τον τοίχο των ") + distance + ".";
            }
            else
            {
                b.Text = SwimLang.T("Πέρασμα ") + distance;
                b.Tip = SwimLang.T("Το κεφάλι περνά το σημείο των ") + distance + ".";
            }

            return b;
        }

        /// <summary>The marks of the technical analysis, as in its tabs.</summary>
        private List<Btn> TechButtons(SwimRace race, int tab, out string title)
        {
            List<Btn> list = new List<Btn>();
            switch (tab)
            {
                case 0:
                    title = race.IsTraining ? SwimLang.T("ΕΚΚΙΝΗΣΗ · G: ΝΕΑ ΠΡΟΣΠΑΘΕΙΑ") : SwimLang.T("ΕΚΚΙΝΗΣΗ");
                    list.Add(B("t-signal", PlayerScreenCommands.SwimStart, SwimLang.T("Σήμα"), null, race.IsTraining ? SwimLang.T("Σήμα εκκίνησης: νέα προσπάθεια εκκίνησης.") : SwimLang.T("Σήμα εκκίνησης.")));
                    list.Add(B("t-reaction", PlayerScreenCommands.SwimReaction, SwimLang.T("Αντίδραση"), null, SwimLang.T("Η πρώτη κίνηση μετά το σήμα.")));
                    list.Add(B("t-hands", PlayerScreenCommands.SwimHandsOff, SwimLang.T("Χέρια"), null, SwimLang.T("Τα χέρια φεύγουν από τον βατήρα.")));
                    list.Add(B("t-backfoot", PlayerScreenCommands.SwimBackFoot, SwimLang.T("Πίσω πόδι"), null, SwimLang.T("Το πίσω πόδι φεύγει από τον βατήρα.")));
                    list.Add(B("t-feetoff", PlayerScreenCommands.SwimFeetOff, SwimLang.T("Αποδέσμευση"), null, SwimLang.T("Το μπροστινό πόδι φεύγει από τον βατήρα.")));
                    list.Add(B("t-entry", PlayerScreenCommands.SwimEntry, SwimLang.T("Είσοδος"), null, SwimLang.T("Το κεφάλι μπαίνει στο νερό.")));
                    list.Add(B("t-kick", PlayerScreenCommands.SwimKick, SwimLang.T("Δελφινισμός"), null, SwimLang.T("Κάθε υποβρύχιος δελφινισμός.")));
                    list.Add(B("t-breakout", PlayerScreenCommands.SwimBreakout, SwimLang.T("Έξοδος"), null, SwimLang.T("Το κεφάλι βγαίνει από το νερό.")));
                    list.Add(B("t-split", PlayerScreenCommands.SwimTechSplit, SwimLang.T("Κεφάλι 5 / 10 / 15"), race.IsTraining ? SplitsDone(SwimPhaseKind.Start, 5, 10, 15) : null, SwimLang.T("Το κεφάλι περνά τα 5, 10 και 15 μέτρα.")));
                    list.Add(B("t-stroke", PlayerScreenCommands.SwimStroke, SwimLang.T("Πρώτη χεριά"), null, SwimLang.T("Η πρώτη χεριά μετά την έξοδο.")));
                    break;
                case 1:
                    title = race.IsTraining ? SwimLang.T("ΣΤΡΟΦΗ · W: ΝΕΑ ΣΤΡΟΦΗ") : SwimLang.T("ΣΤΡΟΦΗ");
                    list.Add(B("t-in5", PlayerScreenCommands.SwimTechSplit, SwimLang.T("Κεφάλι −5"), race.IsTraining ? SplitsDone(SwimPhaseKind.Turn, -5) : null, SwimLang.T("Το κεφάλι 5 μέτρα πριν τον τοίχο.")));
                    list.Add(B("t-last", PlayerScreenCommands.SwimStroke, SwimLang.T("Τελευταία χεριά"), null, SwimLang.T("Η τελευταία χεριά πριν τον τοίχο.")));
                    list.Add(B("t-rotation", PlayerScreenCommands.SwimRotation, SwimLang.T("Περιστροφή"), null, SwimLang.T("Η αρχή της περιστροφής.")));
                    list.Add(B("t-wall", PlayerScreenCommands.SwimWallContact, SwimLang.T("Επαφή"), null, race.IsTraining ? SwimLang.T("Επαφή με τον τοίχο: νέα στροφή.") : SwimLang.T("Επαφή με τον τοίχο.")));
                    list.Add(B("t-pushoff", PlayerScreenCommands.SwimFeetOff, SwimLang.T("Αποκόλληση"), null, SwimLang.T("Τα πόδια φεύγουν από τον τοίχο.")));
                    list.Add(B("t-kick", PlayerScreenCommands.SwimKick, SwimLang.T("Δελφινισμός"), null, SwimLang.T("Κάθε υποβρύχιος δελφινισμός.")));
                    list.Add(B("t-breakout", PlayerScreenCommands.SwimBreakout, SwimLang.T("Έξοδος"), null, SwimLang.T("Το κεφάλι βγαίνει από το νερό.")));
                    list.Add(B("t-out", PlayerScreenCommands.SwimTechSplit, SwimLang.T("Κεφάλι +5 / +10 / +15"), race.IsTraining ? SplitsDone(SwimPhaseKind.Turn, 5, 10, 15) : null, SwimLang.T("Το κεφάλι περνά τα 5, 10 και 15 μέτρα μετά τον τοίχο.")));
                    list.Add(B("t-first", PlayerScreenCommands.SwimStroke, SwimLang.T("Πρώτη χεριά"), null, SwimLang.T("Η πρώτη χεριά μετά την έξοδο.")));
                    break;
                default:
                    title = SwimLang.T("ΣΤΙΓΜΙΟΤΥΠΑ & ΓΩΝΙΕΣ");
                    list.Add(B("t-snapshot", PlayerScreenCommands.SwimSnapshot, SwimLang.T("Στιγμιότυπο"), Count(race.Snapshots.Count), SwimLang.T("Στιγμιότυπο του καρέ για το report.")));
                    list.Add(B("t-angle", PlayerScreenCommands.SwimAngle, SwimLang.T("Γωνία"), Count(race.Angles.Count), SwimLang.T("Μέτρηση γωνίας με κλικ στο βίντεο.")));
                    break;
            }

            return list;
        }

        private string PhaseName(SwimRace race, SwimPhase phase)
        {
            switch (phase)
            {
                case SwimPhase.Start: return SwimLang.T("Εκκίνηση");
                case SwimPhase.Swim: return SwimLang.T("Κολύμβηση");
                case SwimPhase.Turn:
                    // (2.47.0) The wall of an exchange of a relay: «Αλλαγή», not «Στροφή».
                    if (SwimRelay.ExchangeAt(race, manager.CurrentTurnWall) > 0)
                        return string.Format(CultureInfo.InvariantCulture, SwimLang.T("Αλλαγή {0}{1}"), manager.CurrentTurnWall, race.Unit);
                    return SwimLang.T("Στροφή ") + manager.CurrentTurnWall.ToString(CultureInfo.InvariantCulture) + race.Unit;
                default: return SwimLang.T("Τερματισμός");
            }
        }

        private string AutoStrokesState(SwimRace race)
        {
            if (!manager.Settings.AutoStrokes || race.IsTraining)
                return null;
            if (manager.AutoStrokesRunning)
                return SwimLang.T("ανάγνωση…");
            if (manager.PickTarget == SwimPickTarget.StrokeHead && !manager.PickingTrack)
                return SwimLang.T("κλικ στο κεφάλι");
            if (manager.PickTarget == SwimPickTarget.StrokeFeet && !manager.PickingTrack)
                return SwimLang.T("κλικ στα πόδια");

            int wall = manager.StrokeSessionWall;
            return wall > 0 ? SwimLang.T("μέχρι ") + wall.ToString(CultureInfo.InvariantCulture) + race.Unit : SwimLang.T("μετά την έξοδο (B)");
        }

        private static string EventText(SwimRace race)
        {
            string style = SwimPresets.StyleShort(race.Style).ToUpperInvariant();
            if (race.IsTraining)
                return style + " · " + race.PoolLabel;

            string lane = race.Lane > 0 ? SwimLang.T(" · Δ") + race.Lane.ToString(CultureInfo.InvariantCulture) : "";
            return race.DistanceLabel + (race.IsYards ? "YD " : " ") + style + lane;
        }

        /// <summary>
        /// (2.55.7) The distances of the head clicked in the attempt at the playhead, of its kind («5 · 10»; null: none yet): what the
        /// motion sensor is tied to (its speed known to the last of them).
        /// </summary>
        private string SplitsDone(SwimPhaseKind kind, params int[] offsets)
        {
            SwimTechPhase p = manager.CurrentTechPhase;
            if (p == null || p.Kind != kind || p.Splits == null || p.Splits.Count == 0)
                return null;

            List<string> done = offsets.Where(o => p.Splits.ContainsKey(o))
                .Select(o => (o < 0 ? "−" : kind == SwimPhaseKind.Turn ? "+" : "") + Math.Abs(o).ToString(CultureInfo.InvariantCulture)).ToList();
            return done.Count > 0 ? string.Join(" · ", done) : null;
        }

        private static Btn B(string id, PlayerScreenCommands command, string text, string value, string tip)
        {
            return new Btn { Id = id, Command = command, Text = text, Value = value, Tip = tip };
        }

        private static string Seconds(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.00", CultureInfo.InvariantCulture) : null;
        }

        private static string Count(int? value)
        {
            return value.HasValue && value.Value > 0 ? value.Value.ToString(CultureInfo.InvariantCulture) : null;
        }

        private static Color SyncColor(SwimSyncState state)
        {
            switch (state)
            {
                case SwimSyncState.Synced: return SwimTheme.Green;
                case SwimSyncState.Sending: return SwimTheme.Accent;
                case SwimSyncState.Offline: return SwimTheme.Warn;
                case SwimSyncState.Error: return SwimTheme.Red;
                case SwimSyncState.NotConfigured: return SwimTheme.Warn;
                default: return SwimTheme.Dim;
            }
        }

        /// <summary>Key of a command in the settings of Kinovea, as in the badges of the window ("S", "Backspace").</summary>
        internal string KeyOf(PlayerScreenCommands command)
        {
            if (keys == null)
            {
                keys = new Dictionary<PlayerScreenCommands, string>();
                try
                {
                    HotkeyCommand[] hotkeys = HotkeySettingsManager.LoadHotkeys("PlayerScreen") ?? new HotkeyCommand[0];
                    KeysConverter converter = new KeysConverter();
                    foreach (HotkeyCommand h in hotkeys)
                    {
                        if (h == null || h.KeyData == Keys.None)
                            continue;

                        keys[(PlayerScreenCommands)h.CommandCode] = h.KeyData == Keys.Back ? "Backspace" : converter.ConvertToString(h.KeyData);
                    }
                }
                catch (Exception e)
                {
                    log.Error("Could not read the keys of the player screen.", e);
                }
            }

            string key;
            return keys.TryGetValue(command, out key) ? key : "";
        }
        #endregion

        #region Drawing
        /// <summary>A glass panel of the HUD (2.9.0) with glowing corner brackets in the accent, as the graphics on the video.</summary>
        private static void DrawCard(Graphics g, RectangleF r, Color accent)
        {
            if (r.Width < 8 || r.Height < 8)
                return;

            SwimTheme.HudPanel(g, new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), accent);
        }

        /// <summary>The caption of a card in spaced capitals (HUD).</summary>
        private void Caption(Graphics g, string text, RectangleF r, Color color)
        {
            SwimTheme.TrackedText(g, SwimLang.Upper(text), SwimTheme.Ui(6.75f, FontStyle.Bold), color, Rectangle.Round(r), 0.16f);
        }

        /// <summary>Button as those of the window: rounded, key in a badge, the value already measured before the key.</summary>
        private void DrawButton(Graphics g, List<Item> list, string id, RectangleF r, string text, string value, string key, Look look, bool dim, string tip, Action click)
        {
            bool hover = hoverId == id;
            bool pressed = hover && pressedId == id;
            Color accent = look == Look.Danger ? SwimTheme.Red : SwimTheme.Accent;

            if (look != Look.Quiet || hover)
            {
                // HUD (2.9.0): cut corners and a thin line in the accent, glowing on the main and the hovered buttons.
                Color fill = look == Look.Primary ? SwimTheme.AccentDark : SwimTheme.Raised;
                if (pressed)
                    fill = SwimTheme.Pressed;
                else if (hover)
                    fill = look == Look.Primary ? SwimTheme.Mix(SwimTheme.AccentDark, accent, 0.25) : SwimTheme.RaisedHover;
                else if (dim)
                    fill = SwimTheme.Mix(fill, SwimTheme.Back, 0.6);

                Color border = hover ? SwimTheme.Mix(SwimTheme.Border, accent, 0.8) :
                    (look == Look.Primary || look == Look.Danger) && !dim ? SwimTheme.Mix(SwimTheme.Border, accent, 0.5) : SwimTheme.Border;
                SwimTheme.FillRounded(g, fill, r, 6);
                if (!dim && (hover || look == Look.Primary))
                {
                    using (GraphicsPath glowPath = SwimTheme.Rounded(r, 6))
                    using (Pen glow = new Pen(Color.FromArgb(hover ? 70 : 42, accent), 3f))
                        g.DrawPath(glow, glowPath);
                }

                SwimTheme.DrawRounded(g, border, r, 6);
                if (look == Look.Primary || look == Look.Danger)
                {
                    using (SolidBrush b = new SolidBrush(dim ? SwimTheme.Mix(accent, SwimTheme.Back, 0.5) : accent))
                        g.FillRectangle(b, r.Left + 3, r.Top + 7, 2, Math.Max(4, r.Height - 14));
                }
            }

            Color textColor = dim && !hover ? SwimTheme.Faint : (look == Look.Quiet ? SwimTheme.Dim : SwimTheme.Text);
            bool icon = string.IsNullOrEmpty(key) && string.IsNullOrEmpty(value) && text != null && text.Length <= 2;
            float right = r.Right - S(6);
            if (!string.IsNullOrEmpty(key))
            {
                Font badgeFont = SwimTheme.Ui(7f, FontStyle.Bold);
                Size ks = TextRenderer.MeasureText(g, key, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
                float bw = ks.Width + S(8);
                float bh = ks.Height + S(4);
                RectangleF badge = new RectangleF(right - bw, r.Top + (r.Height - bh) / 2, bw, bh);
                SwimTheme.FillRounded(g, SwimTheme.Back, badge, 3);
                SwimTheme.DrawRounded(g, SwimTheme.Mix(SwimTheme.Border, accent, dim ? 0.15 : 0.35), badge, 3);
                Write(g, key, badgeFont, badge, dim && !hover ? SwimTheme.Faint : accent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                right = badge.Left - S(6);
            }

            if (!string.IsNullOrEmpty(value))
            {
                Font valueFont = SwimTheme.Display(9.5f);
                Size vs = TextRenderer.MeasureText(g, value, valueFont, Size.Empty, TextFormatFlags.NoPadding);
                RectangleF vr = new RectangleF(right - vs.Width - 1, r.Top, vs.Width + 2, r.Height);
                Write(g, value, valueFont, vr, dim && !hover ? SwimTheme.Faint : SwimTheme.Accent,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                right = vr.Left - S(6);
            }

            Font font = SwimTheme.Ui(r.Height >= S(44) ? 10f : (r.Height >= S(30) ? 9f : 8.25f), FontStyle.Bold);
            if (icon)
            {
                Write(g, text, font, r, textColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
            else
            {
                float textLeft = r.Left + S(look == Look.Primary || look == Look.Danger ? 12 : 9);
                RectangleF tr = new RectangleF(textLeft, r.Top, Math.Max(4, right - textLeft), r.Height);
                Write(g, text, font, tr, textColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }

            // (2.26.1) The button that «Δείξε μου» of the assistant lit.
            if (id != null && id == spotId)
                DrawSpot(g, r);

            list.Add(new Item { Id = id, Bounds = r, Tip = tip, Click = click });
        }

        /// <summary>A button of the list (SwimBarButton) at its place in the bar.</summary>
        private void DrawButton(Graphics g, List<Item> list, SwimBarButton b, RectangleF r)
        {
            DrawButton(g, list, b.Id, r, b.Text, b.Value, b.Key, b.Look, b.Dim, b.Tip, b.Click);
        }

        /// <summary>
        /// (2.39.1) The 📍 beside a mark: a button with a pin (drawn, not a glyph of a font) over the distance of its event (measured in the
        /// accent, ≈ the estimate and – none dim); the pin alone in a low row.
        /// </summary>
        private void DrawPin(Graphics g, List<Item> list, SwimBarButton b, RectangleF r)
        {
            DrawButton(g, list, b.Id, r, "", null, null, b.Look, b.Dim, b.Tip, b.Click);
            bool hover = hoverId == b.Id;
            bool two = r.Height >= S(28) && !string.IsNullOrEmpty(b.Value);
            float ph = Math.Min(S(13), r.Height * 0.45f);
            float pw = ph * 0.78f;
            float valueHeight = S(11);
            float cx = r.Left + r.Width / 2;
            float top = two ? r.Top + (r.Height - ph - S(1) - valueHeight) / 2 : r.Top + (r.Height - ph) / 2;
            Color ink = b.Look == Look.Primary || hover ? Color.White : (b.Dim ? SwimTheme.Faint : SwimTheme.Text);
            SmoothingMode smoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath pin = new GraphicsPath(FillMode.Alternate))
            {
                // The head (a circle without its lower wedge), the point under it, the hole.
                pin.AddArc(cx - pw / 2, top, pw, pw, 150, 240);
                pin.AddLine(cx + pw / 2 * (float)Math.Cos(Math.PI / 6), top + pw / 2 + pw / 2 * 0.5f, cx, top + ph);
                pin.CloseFigure();
                float hole = pw * 0.38f;
                pin.AddEllipse(cx - hole / 2, top + pw / 2 - hole / 2, hole, hole);
                using (SolidBrush brush = new SolidBrush(ink))
                    g.FillPath(brush, pin);
            }

            g.SmoothingMode = smoothing;
            if (!two)
                return;

            Color color = b.Look == Look.Primary ? Color.White : b.Value == "–" || b.Value.StartsWith("≈", StringComparison.Ordinal) ? SwimTheme.Dim : SwimTheme.Accent;
            Write(g, b.Value, SwimTheme.Ui(7f, FontStyle.Bold), new RectangleF(r.Left + S(1), top + ph + S(1), r.Width - S(2), valueHeight), color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.SingleLine);
        }

        /// <summary>Tabs of the phases. The tab of the phase of the video is in the accent color when another one is shown.</summary>
        private void DrawTabs(Graphics g, List<Item> list, RectangleF r, string[] names, string[] tips, int selected, int automatic)
        {
            // HUD (2.9.0): a dark strip, the shown phase bright with a glowing line under it.
            SwimTheme.FillRounded(g, SwimTheme.Input, r, 4);
            SwimTheme.DrawRounded(g, SwimTheme.Border, r, 4);
            float w = r.Width / names.Length;
            Font font = SwimTheme.Ui(7.5f, FontStyle.Bold);
            for (int i = 0; i < names.Length; i++)
            {
                string id = "tab" + i.ToString(CultureInfo.InvariantCulture);
                RectangleF cell = new RectangleF(r.Left + i * w + 2, r.Top + 2, w - 4, r.Height - 4);
                if (i == selected)
                {
                    using (LinearGradientBrush under = new LinearGradientBrush(new RectangleF(cell.X, cell.Y - 1, cell.Width, cell.Height + 2),
                        Color.FromArgb(10, SwimTheme.Accent), Color.FromArgb(70, SwimTheme.Accent), LinearGradientMode.Vertical))
                        g.FillRectangle(under, cell);
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(80, SwimTheme.Accent)))
                        g.FillRectangle(glow, cell.Left + 3, cell.Bottom - 4, cell.Width - 6, 4);
                    using (SolidBrush line = new SolidBrush(SwimTheme.Accent))
                        g.FillRectangle(line, cell.Left + 5, cell.Bottom - 2, cell.Width - 10, 2);
                }
                else if (hoverId == id)
                {
                    SwimTheme.FillRounded(g, SwimTheme.RaisedHover, cell, 3);
                }

                Color color = i == selected ? Color.White : (i == automatic ? SwimTheme.Accent : SwimTheme.Dim);
                Write(g, names[i], font, cell, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

                int index = i;
                string tip = tips[i] + (i == automatic ? SwimLang.T(" (η φάση του βίντεο)") : "");
                list.Add(new Item { Id = id, Bounds = cell, Tip = tip, Click = () => ChooseTab(index, automatic) });
            }
        }

        /// <summary>Chips (caption and value), from left to right on as many lines as needed. Returns the bottom of the last line.</summary>
        private float ChipRows(Graphics g, List<SwimChip> chips, float left, float top, float right, float height, bool draw)
        {
            Font captionFont = SwimTheme.Ui(6.5f, FontStyle.Bold);
            Font valueFont = SwimTheme.Ui(9.5f, FontStyle.Bold);
            float x = left;
            float y = top;
            float bottom = top;
            foreach (SwimChip chip in chips)
            {
                Size vs = TextRenderer.MeasureText(g, chip.Value ?? "", valueFont, Size.Empty, TextFormatFlags.NoPadding);
                Size cs = TextRenderer.MeasureText(g, chip.Caption ?? "", captionFont, Size.Empty, TextFormatFlags.NoPadding);
                float w = Math.Min(right - left, Math.Max(vs.Width, cs.Width) + S(13));
                if (x > left && x + w > right)
                {
                    x = left;
                    y += height + S(5);
                }

                if (draw)
                {
                    // HUD (2.9.0): an outlined chip, its caption spaced.
                    RectangleF box = new RectangleF(x, y, w, height);
                    SwimTheme.FillRounded(g, SwimTheme.Raised, box, 4);
                    SwimTheme.DrawRounded(g, SwimTheme.Mix(SwimTheme.Border, chip.Color, 0.25), box, 4);
                    Write(g, chip.Caption, captionFont, new RectangleF(x + S(6), y + S(3), w - S(9), cs.Height + 2), SwimTheme.Dim,
                        TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                    Write(g, chip.Value, valueFont, new RectangleF(x + S(6), y + S(3) + cs.Height, w - S(9), height - S(5) - cs.Height), chip.Color,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                }

                x += w + S(6);
                bottom = y + height;
            }

            return bottom;
        }

        private static void CellRight(Graphics g, string text, Font font, float right, RectangleF row, Color color)
        {
            if (string.IsNullOrEmpty(text))
                return;

            Size size = TextRenderer.MeasureText(g, text, font, Size.Empty, TextFormatFlags.NoPadding);
            Write(g, text, font, new RectangleF(right - size.Width - 1, row.Top, size.Width + 2, row.Height), color,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        private static void Write(Graphics g, string text, Font font, RectangleF r, Color color, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text) || r.Width < 1 || r.Height < 1)
                return;

            TextRenderer.DrawText(g, text, font, Rectangle.Round(r), color, flags | TextFormatFlags.NoPadding);
        }
        #endregion
    }
    /// <summary>
    /// (2.56.0) The bar of the clicks of the distances above a video of a recording with the motion sensor («όλα μαζί», the video of all
    /// the cameras, a camera), in any Kinovea (the window of the videos «Προβολή Swim» too) and without the analysis: the kind of the
    /// attempt (from the recording; a click on it changes it: start, swim of 25 m, turn), the signal at 0 m from the horn, the buttons of
    /// the distances (the next one amber, the ones clicked green with their time from the signal; again at another frame: moved there;
    /// a right click: gone), the speed with them, «Πλήρης ανάλυση ▶» (the window of the cameras makes «όλα μαζί» again with them and its
    /// PDF, and shows it here in its place). The clicks on the clock of the sensor in the companion of its log (SwimSensorCompanion),
    /// where «όλα μαζί» put this video on that clock. As the mockup «Μακέτα κλικ 5-10-15 πάνω από το βίντεο» (11.12.2026).
    /// </summary>
    internal sealed class SwimClicksBar : Control
    {
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);
        private static readonly object barsLock = new object();
        private static readonly Dictionary<PlayerScreenUserInterface, SwimClicksBar> bars = new Dictionary<PlayerScreenUserInterface, SwimClicksBar>();

        /// <summary>Its height at 96 dpi.</summary>
        public const int Height96 = 64;

        /// <summary>«Πλήρης ανάλυση ▶» waits this long for «όλα μαζί» before it says it did not come.</summary>
        private static readonly TimeSpan FullWait = TimeSpan.FromSeconds(120);

        private static readonly Color BarBack = Color.FromArgb(6, 18, 28);
        private static readonly Color DoneBack = Color.FromArgb(14, 60, 36);
        private static readonly Color DoneLine = Color.FromArgb(92, 220, 140);
        private static readonly Color NextBack = Color.FromArgb(48, 34, 8);

        private readonly PlayerScreenUserInterface screen;
        private readonly Timer poll = new Timer { Interval = 1000 };
        private readonly List<KeyValuePair<RectangleF, Action<MouseButtons>>> hits = new List<KeyValuePair<RectangleF, Action<MouseButtons>>>();
        private FrameServerPlayer server;
        private string videoPath = "";
        private string takeId = "";
        private string logPath = "";
        private string recordedKind = SwimSensorClicks.KindStart;
        private string style = "fs";
        private SwimSensorClicks clicks = new SwimSensorClicks();
        private double videoAt0 = double.NaN;
        private double horn = double.NaN;
        private bool hornHeard;
        private double zero = double.NaN;
        private DateTime companionStamp = DateTime.MinValue;
        private string result = "";
        private string resultNote = "";
        private int resultVersion;
        private DateTime fullAsked = DateTime.MinValue;
        private bool room = true;
        private int lastHeight;
        private int polls;

        // (2.56.1) Where the videos of a recording are on the clock of the sensor, found here for a recording made before 2.56.0 (or for
        // the video of a camera before «όλα μαζί»): once a video, in the background.
        private static readonly HashSet<string> located = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool locating;

        private SwimClicksBar(PlayerScreenUserInterface screen)
        {
            this.screen = screen;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            BackColor = BarBack;
            poll.Tick += (s, e) => Poll();
        }

        #region The bars of the screens
        /// <summary>
        /// A video loaded in a screen (ScreenManager): the bar above it when it is a video of a recording with the motion sensor (a start
        /// or a turn of the technique; not a race), else none.
        /// </summary>
        public static void VideoLoaded(PlayerScreenUserInterface screen, FrameServerPlayer server)
        {
            VideoLoaded(screen, server, 0);
        }

        private static void VideoLoaded(PlayerScreenUserInterface screen, FrameServerPlayer server, int retry)
        {
            if (screen == null || server == null || screen.IsDisposed || SwimAnalysisManager.InBackground(screen))
                return;

            try
            {
                string path = server.Loaded && server.VideoReader != null ? server.VideoReader.FilePath : null;
                SwimTake take = string.IsNullOrEmpty(path) ? null : SwimGoProTakes.TakeOfVideo(path);
                bool wanted = Wanted(take);

                // A video opened just as its recording was written by the window of the cameras: looked for again twice.
                if (take == null && retry < 2 && !string.IsNullOrEmpty(path))
                    LookAgain(screen, server, path, retry + 1);

                SwimClicksBar bar;
                lock (barsLock)
                    bars.TryGetValue(screen, out bar);

                if (!wanted)
                {
                    if (bar != null)
                        Remove(screen);
                    return;
                }

                if (bar == null || bar.IsDisposed)
                {
                    bar = new SwimClicksBar(screen);
                    lock (barsLock)
                        bars[screen] = bar;
                    screen.panelCenter.Controls.Add(bar);
                    bar.BringToFront();
                    screen.Disposed += Screen_Disposed;
                }

                bar.ShowFor(server, path, take);
                screen.SwimLayoutChanged();
            }
            catch (Exception e)
            {
                log.Error("The bar of the clicks could not be shown.", e);
            }
        }

        /// <summary>A start or a turn of the technique with the motion sensor: its log down, or still to come down.</summary>
        private static bool Wanted(SwimTake take)
        {
            if (take == null || take.Sensor == null || take.Details == null || take.Details.Kind == SwimTakeDetails.KindRace)
                return false;

            return !string.IsNullOrEmpty(take.Sensor.Path) ? System.IO.File.Exists(take.Sensor.Path) : take.Sensor.Pending;
        }

        private static void LookAgain(PlayerScreenUserInterface screen, FrameServerPlayer server, string path, int retry)
        {
            Timer again = new Timer { Interval = retry == 1 ? 1500 : 4000 };
            again.Tick += (s, e) =>
            {
                again.Stop();
                again.Dispose();
                if (!screen.IsDisposed && server.Loaded && server.VideoReader != null &&
                    string.Equals(server.VideoReader.FilePath, path, StringComparison.OrdinalIgnoreCase))
                    VideoLoaded(screen, server, retry);
            };
            again.Start();
        }

        private static void Screen_Disposed(object sender, EventArgs e)
        {
            PlayerScreenUserInterface s = sender as PlayerScreenUserInterface;
            if (s != null)
                Remove(s);
        }

        private static void Remove(PlayerScreenUserInterface screen)
        {
            SwimClicksBar bar;
            lock (barsLock)
            {
                if (!bars.TryGetValue(screen, out bar))
                    return;
                bars.Remove(screen);
            }

            screen.Disposed -= Screen_Disposed;
            if (bar != null && !bar.IsDisposed)
            {
                bar.poll.Stop();
                if (bar.Parent != null)
                    bar.Parent.Controls.Remove(bar);
                bar.Dispose();
            }

            if (!screen.IsDisposed)
                screen.SwimLayoutChanged();
        }

        /// <summary>
        /// The height the bar takes above the image of a screen (0: none), its place set between the bars of the analysis on the sides
        /// (`side`: their width). From the thread of the export (the image placed out of the screen): the height of before, untouched.
        /// </summary>
        public static int Layout(PlayerScreenUserInterface screen, Size viewport, int side)
        {
            SwimClicksBar bar;
            lock (barsLock)
            {
                if (screen == null || !bars.TryGetValue(screen, out bar) || bar == null || bar.IsDisposed)
                    return 0;
            }

            if (screen.InvokeRequired)
                return bar.room ? bar.lastHeight : 0;
            if (SwimAnalysisManager.InBackground(screen))
                return 0;

            float scale = Math.Max(1f, bar.DeviceDpi / 96f);
            int h = (int)Math.Round(Height96 * scale);
            bool fits = viewport.Height >= 4 * h && viewport.Width - 2 * side >= 640 * scale;
            bar.room = fits;
            bar.lastHeight = fits ? h : 0;
            if (bar.Visible != fits)
                bar.Visible = fits;
            if (!fits)
                return 0;

            Rectangle bounds = new Rectangle(side, 0, Math.Max(1, viewport.Width - 2 * side), h);
            if (bar.Bounds != bounds)
                bar.Bounds = bounds;
            return h;
        }
        #endregion

        #region Its recording and its clicks
        private void ShowFor(FrameServerPlayer server, string path, SwimTake take)
        {
            bool same = string.Equals(videoPath, path, StringComparison.OrdinalIgnoreCase) && takeId == take.Id;
            this.server = server;
            videoPath = path;
            takeId = take.Id;
            logPath = take.Sensor.Path ?? "";
            recordedKind = take.Details.Kind == SwimTakeDetails.KindStart ? SwimSensorClicks.KindStart : SwimSensorClicks.KindTurn;
            style = !string.IsNullOrEmpty(take.Details.Style) ? take.Details.Style : "fs";
            if (!same)
            {
                fullAsked = DateTime.MinValue;
                result = "";
                resultNote = "";
            }

            Reload(true);
            poll.Start();
            Invalidate();
        }

        private DateTime CompanionStamp()
        {
            if (string.IsNullOrEmpty(logPath))
                return DateTime.MinValue;

            try
            {
                string path = SwimSensorCompanion.PathOf(logPath);
                return System.IO.File.Exists(path) ? System.IO.File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            }
            catch (Exception)
            {
                return DateTime.MinValue;
            }
        }

        /// <summary>The companion read again when it changed: where this video is on the clock of the sensor, its horn, the clicks.</summary>
        private void Reload(bool force)
        {
            DateTime stamp = CompanionStamp();
            if (!force && stamp == companionStamp)
                return;

            companionStamp = stamp;
            Newtonsoft.Json.Linq.JObject o = string.IsNullOrEmpty(logPath) ? null : SwimSensorCompanion.Read(logPath);
            videoAt0 = SwimSensorCompanion.VideoAt0(o, videoPath);
            horn = SwimSensorCompanion.Horn(o, out hornHeard);
            // (2.56.11) The horn as the log takes it now: heard by the videos when its lateness can be, else as the lateness taken on
            // this computer (the one kept by «όλα μαζί» before could be 2.93 s late: 14.12.2026).
            try
            {
                SwimSensorTrack track = string.IsNullOrEmpty(logPath) ? null : SwimSensorTrack.OfLog(logPath);
                if (track != null && track.Horns.Count > 0)
                {
                    horn = track.Horns[track.Horns.Count - 1];
                    hornHeard = track.HornHeard;
                }
            }
            catch (Exception e)
            {
                log.Error("The horn of the log could not be read.", e);
            }

            SwimSensorClicks kept = SwimSensorCompanion.ClicksOf(o);
            clicks = kept ?? new SwimSensorClicks { Kind = recordedKind };
            if (string.IsNullOrEmpty(clicks.Kind))
                clicks.Kind = recordedKind;
            zero = horn;
            if (double.IsNaN(videoAt0))
                Locate();

            // «Πλήρης ανάλυση ▶» done: «όλα μαζί» made with the clicks asked for (it opens in the window by itself).
            DateTime full = SwimSensorClicks.Utc(clicks.Full);
            if (fullAsked != DateTime.MinValue && full != DateTime.MinValue && SwimSensorClicks.Utc(clicks.MadeFor) >= full)
                fullAsked = DateTime.MinValue;
            Compute();
            Invalidate();
        }

        /// <summary>
        /// (2.56.1) This video not yet on the clock of the sensor (a recording made before 2.56.0, or a camera before «όλα μαζί»): found
        /// as «όλα μαζί» finds it, in the background, once.
        /// </summary>
        private void Locate()
        {
            if (locating || string.IsNullOrEmpty(logPath) || string.IsNullOrEmpty(videoPath) || screen == null)
                return;

            lock (located)
            {
                if (!located.Add(videoPath))
                    return;
            }

            locating = true;
            string video = videoPath;
            System.Threading.Tasks.Task.Run(() =>
            {
                bool ok = false;
                try
                {
                    SwimTake take = SwimGoProTakes.TakeOfVideo(video);
                    ok = SwimTakeTogether.KeepPositions(SwimTakeComposite.Ffmpeg, take, System.Threading.CancellationToken.None);
                }
                catch (Exception e)
                {
                    log.Error("The video could not be put on the clock of the sensor.", e);
                }

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            locating = false;
                            if (string.Equals(videoPath, video, StringComparison.OrdinalIgnoreCase))
                                Reload(true);
                            Invalidate();
                        }));
                    }
                }
                catch (InvalidOperationException)
                {
                }

                log.WarnFormat("Clicks of the distances: the video put on the clock of the sensor here: {0}.", ok);
            });
            Invalidate();
        }

        private void Poll()
        {
            if (IsDisposed)
                return;

            // The log still to come down: its recording looked at again every 3 s (the window of the cameras writes it).
            if (string.IsNullOrEmpty(logPath) && ++polls % 3 == 0)
            {
                SwimTake take = SwimGoProTakes.TakeOfVideo(videoPath);
                if (take == null || !Wanted(take))
                {
                    Remove(screen);
                    return;
                }

                if (!string.IsNullOrEmpty(take.Sensor.Path))
                {
                    logPath = take.Sensor.Path;
                    Reload(true);
                }
            }

            Reload(false);
            if (fullAsked != DateTime.MinValue)
                Invalidate();
        }

        private string Kind
        {
            get { return string.IsNullOrEmpty(clicks.Kind) ? recordedKind : clicks.Kind; }
        }

        /// <summary>The second of this video now (its first frame at 0, as ffmpeg made «όλα μαζί»); NaN without a video.</summary>
        private double VideoNow()
        {
            if (server == null || !server.Loaded || server.VideoReader == null)
                return double.NaN;

            var info = server.VideoReader.Info;
            double tps = info.AverageTimeStampsPerSeconds;
            return tps > 0 ? (screen.CurrentTimestamp - info.FirstTimeStamp) / tps : double.NaN;
        }

        private void ClickDistance(int metres, MouseButtons button)
        {
            if (button == MouseButtons.Right)
            {
                if (clicks.Of(metres) == null)
                    return;
                clicks.At.RemoveAll(c => c.Metres == metres);
            }
            else
            {
                double t = VideoNow();
                if (double.IsNaN(t) || double.IsNaN(videoAt0))
                    return;
                clicks.Set(metres, videoAt0 + t);
            }

            clicks.Kind = Kind;
            Keep();
        }

        /// <summary>The kind changed (start → swim of 25 m → turn): the clicks of 5/10/15 stay between start and swim; a turn starts again.</summary>
        private void CycleKind()
        {
            string now = Kind;
            string next = now == SwimSensorClicks.KindStart ? SwimSensorClicks.KindSwim : now == SwimSensorClicks.KindSwim ? SwimSensorClicks.KindTurn : SwimSensorClicks.KindStart;
            if (now == SwimSensorClicks.KindTurn || next == SwimSensorClicks.KindTurn)
                clicks.At.Clear();
            else
                clicks.At.RemoveAll(c => !SwimSensorClicks.DistancesOf(next).Contains(c.Metres));

            clicks.Kind = next;
            Keep();
        }

        private void Keep()
        {
            if (string.IsNullOrEmpty(logPath))
                return;

            clicks.Source = "bar";
            clicks.Changed = SwimSensorClicks.Now();
            if (!SwimSensorCompanion.KeepClicks(logPath, clicks))
                log.Error("The clicks could not be kept with the log of the sensor.");
            companionStamp = CompanionStamp();
            Compute();
            Invalidate();
            screen.SwimBarClicked();
        }

        /// <summary>«Πλήρης ανάλυση ▶»: the window of the cameras makes «όλα μαζί» again with the clicks and its PDF, and shows it here.</summary>
        private void AskFull()
        {
            if (string.IsNullOrEmpty(logPath) || Kind == SwimSensorClicks.KindTurn || clicks.At.Count == 0 || double.IsNaN(videoAt0) || Waiting)
                return;

            clicks.Changed = SwimSensorClicks.Now();
            clicks.Full = clicks.Changed;
            clicks.Source = "bar";
            if (!SwimSensorCompanion.KeepClicks(logPath, clicks))
                log.Error("«Πλήρης ανάλυση» could not be kept with the log of the sensor.");
            companionStamp = CompanionStamp();
            fullAsked = DateTime.UtcNow;
            log.WarnFormat("Clicks of the distances: «Πλήρης ανάλυση» asked ({0} clicks).", clicks.At.Count);
            Invalidate();
            screen.SwimBarClicked();
        }

        private bool Waiting
        {
            get { return fullAsked != DateTime.MinValue && DateTime.UtcNow - fullAsked < FullWait; }
        }

        /// <summary>The speed with the clicks (as «όλα μαζί» makes it), in the background: the time to the last one and the highest.</summary>
        private void Compute()
        {
            int version = ++resultVersion;
            result = "";
            resultNote = "";
            if (Kind == SwimSensorClicks.KindTurn || clicks.At.Count == 0)
                return;

            List<KeyValuePair<double, double>> head = clicks.Head();
            double touch = clicks.Touch, hornNow = horn;
            string sensorLog = logPath, st = style;
            SwimSensorClick last = clicks.At.OrderBy(c => c.Sensor).Last();
            System.Threading.Tasks.Task.Run(() =>
            {
                string r = "", note = "";
                double z = double.NaN;
                try
                {
                    SwimSensorTrack track = SwimSensorTrack.OfLog(sensorLog);
                    if (track != null && head.Count > 0)
                    {
                        SwimImuAnalysis a = SwimImuAnalysis.Analyze(track.Recording, st, hornNow, head, touch);
                        if (a.SpeedKnown && !double.IsNaN(a.Motion))
                        {
                            bool fromHorn = !double.IsNaN(hornNow) && hornNow <= a.Motion + 0.5;
                            z = fromHorn ? hornNow : a.Motion;
                            string where = last.Metres >= 25 ? SwimLang.T("25 μ. (άγγιγμα)") : last.Metres.ToString(CultureInfo.InvariantCulture) + SwimLang.T(" μ.");
                            // The numbers with a point, as on «όλα μαζί» and its PDF (this thread has the culture of Windows).
                            string secs = (last.Sensor - z).ToString("0.00", CultureInfo.InvariantCulture);
                            string top = a.MaxSpeed.ToString("0.00", CultureInfo.InvariantCulture);
                            r = SwimLang.F($"{where} σε {secs} s · μέγιστη {top} m/s");
                            note = !fromHorn ? SwimLang.T("χωρίς κόρνα: οι χρόνοι από την πρώτη κίνηση") :
                                SwimLang.T("ταχύτητα δεμένη στα κλικ");
                        }
                    }
                }
                catch (Exception e)
                {
                    log.Error("The speed of the clicks could not be found.", e);
                }

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            if (version != resultVersion)
                                return;
                            result = r;
                            resultNote = note;
                            if (!double.IsNaN(z))
                                zero = z;
                            Invalidate();
                        }));
                    }
                }
                catch (InvalidOperationException)
                {
                }
            });
        }
        #endregion

        #region Drawing and clicks
        private static string KindName(string kind)
        {
            switch (kind)
            {
                case SwimSensorClicks.KindSwim: return SwimLang.T("ΚΟΛΥΜΒΗΣΗ 25 Μ.");
                case SwimSensorClicks.KindTurn: return SwimLang.T("ΣΤΡΟΦΗ");
                default: return SwimLang.T("ΕΚΚΙΝΗΣΗ");
            }
        }

        private string Label(int metres, bool tight)
        {
            if (metres < 0)
                return "−" + (-metres).ToString(CultureInfo.InvariantCulture) + SwimLang.T(" μ.");
            // (2.56.14) The 0 of a turn: the wall, at the moment of the contact.
            if (Kind == SwimSensorClicks.KindTurn && metres == 0)
                return SwimLang.T("0 μ.");
            if (Kind == SwimSensorClicks.KindTurn)
                return "+" + metres.ToString(CultureInfo.InvariantCulture) + SwimLang.T(" μ.");
            if (metres >= 25 && !tight)
                return SwimLang.T("25 μ. · άγγιγμα");
            return metres.ToString(CultureInfo.InvariantCulture) + SwimLang.T(" μ.");
        }

        /// <summary>
        /// How much the bar draws in its width: everything; without the hint between; the signal as a small chip; «▶» alone on the
        /// right; the buttons tight (the 25 as «25 μ.»). Each step only when the one before does not fit (two screens, the bars of the
        /// analysis on the sides).
        /// </summary>
        private int Compactness(Graphics g, float s, string kind, string chipTop, string chipBottom)
        {
            Font kindFont = SwimTheme.Ui(9.75f, FontStyle.Bold), cap = SwimTheme.Ui(7f, FontStyle.Bold), small = SwimTheme.Ui(7.25f, FontStyle.Regular);
            Font chipFont = SwimTheme.Ui(8.25f, FontStyle.Bold), bf = SwimTheme.Ui(9.75f, FontStyle.Bold);
            float kindW = Math.Max(Measure(g, SwimLang.T("ΚΛΙΚ ΑΠΟΣΤΑΣΕΩΝ"), cap), Measure(g, KindName(kind), kindFont) + 14 * s) + 12 * s + 10 * s;
            float chipW = Math.Max(Measure(g, chipTop, chipFont), Measure(g, chipBottom, small)) + 34 * s + 10 * s;
            float chipSmall = Measure(g, SwimLang.T("0 μ."), chipFont) + 34 * s + 10 * s;
            float fullW = Measure(g, SwimLang.T("Πλήρης ανάλυση ▶"), bf) + 32 * s + 14 * s;
            float fullSmall = Measure(g, "▶", bf) + 28 * s + 14 * s;
            float buttons = 0, tight = 0;
            foreach (int m in SwimSensorClicks.DistancesOf(kind))
            {
                float w = Measure(g, Label(m, false), bf) + 40 * s;
                float wt = Measure(g, Label(m, true), bf) + 30 * s;
                buttons += w + 8 * s;
                tight += wt + 6 * s;
            }

            float room = Width - 14 * s;
            float text = 6 * s + 60 * s + 12 * s;
            if (kindW + chipW + buttons + text + fullW <= room)
                return 0;
            if (kindW + chipW + buttons + 12 * s + fullW <= room)
                return 1;
            if (kindW + chipSmall + buttons + 12 * s + fullW <= room)
                return 2;
            if (kindW + chipSmall + buttons + 12 * s + fullSmall <= room)
                return 3;
            return 4;
        }

        private static float Measure(Graphics g, string text, Font font)
        {
            return TextRenderer.MeasureText(g, text, font, Size.Empty, TextFormatFlags.NoPadding).Width;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BarBack);
            hits.Clear();
            float s = Math.Max(1f, DeviceDpi / 96f);
            float h = Height;
            using (Pen line = new Pen(SwimTheme.Border))
                g.DrawLine(line, 0, h - 1, Width, h - 1);

            bool known = !double.IsNaN(videoAt0);
            string kind = Kind;

            // The 0 m: the signal from the horn (a turn: the wall).
            string chipTop, chipBottom;
            Color chipColor;
            if (kind == SwimSensorClicks.KindTurn)
            {
                chipTop = SwimLang.T("0 μ. · τοίχος");
                chipBottom = SwimLang.T("η επαφή");
                chipColor = SwimTheme.Dim;
            }
            else if (!double.IsNaN(horn))
            {
                chipTop = SwimLang.T("0 μ. · σήμα");
                chipBottom = hornHeard ? SwimLang.T("από την κόρνα") : SwimLang.T("από το ρολόι");
                chipColor = hornHeard ? DoneLine : SwimTheme.Amber;
            }
            else
            {
                chipTop = SwimLang.T("0 μ. · κίνηση");
                chipBottom = SwimLang.T("χωρίς κόρνα");
                chipColor = SwimTheme.Faint;
            }

            int compact = Compactness(g, s, kind, chipTop, chipBottom);
            bool showText = compact == 0, smallChip = compact >= 2, smallFull = compact >= 3, tight = compact >= 4;

            // The kind of the attempt: a click changes it.
            Font cap = SwimTheme.Ui(7f, FontStyle.Bold), kindFont = SwimTheme.Ui(9.75f, FontStyle.Bold);
            string capText = SwimLang.T("ΚΛΙΚ ΑΠΟΣΤΑΣΕΩΝ"), kindText = KindName(kind);
            float x = 14 * s;
            Size capSize = TextRenderer.MeasureText(g, capText, cap, Size.Empty, TextFormatFlags.NoPadding);
            Size kindSize = TextRenderer.MeasureText(g, kindText, kindFont, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, capText, cap, new Point((int)x, (int)(13 * s)), SwimTheme.Dim, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, kindText, kindFont, new Point((int)x, (int)(31 * s)), SwimTheme.Amber, TextFormatFlags.NoPadding);
            float tx = x + kindSize.Width + 6 * s, ty = 31 * s + kindSize.Height / 2f;
            using (SolidBrush brush = new SolidBrush(SwimTheme.Amber))
                g.FillPolygon(brush, new[] { new PointF(tx, ty - 2 * s), new PointF(tx + 8 * s, ty - 2 * s), new PointF(tx + 4 * s, ty + 3 * s) });
            RectangleF kindRect = new RectangleF(x - 6 * s, 6 * s, Math.Max(capSize.Width, kindSize.Width + 14 * s) + 12 * s, h - 12 * s);
            hits.Add(new KeyValuePair<RectangleF, Action<MouseButtons>>(kindRect, b => CycleKind()));
            x = kindRect.Right + 10 * s;

            float top = 12 * s, bh = h - 24 * s;
            Font small = SwimTheme.Ui(7.25f, FontStyle.Regular), chipFont = SwimTheme.Ui(8.25f, FontStyle.Bold);
            string chipText = smallChip ? SwimLang.T("0 μ.") : chipTop;
            float chipW = (smallChip ? Measure(g, chipText, chipFont) : Math.Max(Measure(g, chipTop, chipFont), Measure(g, chipBottom, small))) + 34 * s;
            RectangleF chip = new RectangleF(x, top, chipW, bh);
            SwimTheme.FillRounded(g, SwimTheme.Mix(BarBack, chipColor, 0.12), chip, 6);
            SwimTheme.DrawRounded(g, SwimTheme.Mix(BarBack, chipColor, 0.55), chip, 6);
            if (kind != SwimSensorClicks.KindTurn && hornHeard)
                Tick(g, chip.X + 9 * s, chip.Y + bh / 2f - 3 * s, 10 * s, chipColor);
            if (smallChip)
            {
                Size cs = TextRenderer.MeasureText(g, chipText, chipFont, Size.Empty, TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, chipText, chipFont, new Point((int)(chip.X + 24 * s), (int)(chip.Y + (bh - cs.Height) / 2f)), chipColor, TextFormatFlags.NoPadding);
            }
            else
            {
                TextRenderer.DrawText(g, chipTop, chipFont, new Point((int)(chip.X + 24 * s), (int)(chip.Y + 4 * s)), chipColor, TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, chipBottom, small, new Point((int)(chip.X + 24 * s), (int)(chip.Y + bh / 2f + 1 * s)), SwimTheme.Dim, TextFormatFlags.NoPadding);
            }

            x = chip.Right + 10 * s;

            // The distances: the next one amber, the clicked ones green with their time from the signal.
            Font bf = SwimTheme.Ui(9.75f, FontStyle.Bold);
            int[] distances = SwimSensorClicks.DistancesOf(kind);
            int next = distances.FirstOrDefault(m => clicks.Of(m) == null);
            bool anyNext = distances.Any(m => clicks.Of(m) == null);
            foreach (int m in distances)
            {
                SwimSensorClick c = clicks.Of(m);
                string text = Label(m, tight);
                string sub = c != null && !double.IsNaN(zero) ? (c.Sensor - zero).ToString("0.00", CultureInfo.InvariantCulture) + " s" : null;
                float pad = tight ? 30 * s : (c != null ? 40 : 28) * s;
                float w = Measure(g, text, bf) + pad;
                if (sub != null)
                    w = Math.Max(w, Measure(g, sub, small) + pad);
                RectangleF r = new RectangleF(x, top, w, bh);
                Color fill, edge, ink;
                if (!known)
                {
                    fill = SwimTheme.Mix(BarBack, SwimTheme.Raised, 0.5);
                    edge = SwimTheme.Mix(BarBack, SwimTheme.Border, 0.6);
                    ink = SwimTheme.Faint;
                }
                else if (c != null)
                {
                    fill = DoneBack;
                    edge = DoneLine;
                    ink = DoneLine;
                }
                else if (anyNext && m == next)
                {
                    fill = NextBack;
                    edge = SwimTheme.Amber;
                    ink = SwimTheme.Amber;
                }
                else
                {
                    fill = SwimTheme.Back;
                    edge = SwimTheme.Mix(SwimTheme.Border, SwimTheme.Accent, 0.6);
                    ink = SwimTheme.Accent;
                }

                SwimTheme.FillRounded(g, fill, r, 6);
                using (GraphicsPath path = SwimTheme.Rounded(r, 6))
                using (Pen pen = new Pen(edge, c != null || (anyNext && m == next) ? 2f * s : 1.2f * s))
                    g.DrawPath(pen, path);

                float lx = r.X + (c != null ? (tight ? 22 : 30) : (tight ? 15 : 14)) * s;
                if (c != null)
                    Tick(g, r.X + (tight ? 6 : 10) * s, sub != null ? r.Y + 7 * s : r.Y + bh / 2f - 4 * s, (tight ? 10 : 12) * s, DoneLine);
                if (sub != null)
                {
                    TextRenderer.DrawText(g, text, bf, new Point((int)lx, (int)(r.Y + 3 * s)), ink, TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, sub, small, new Point((int)lx, (int)(r.Y + bh / 2f + 2 * s)), SwimTheme.AccentPale, TextFormatFlags.NoPadding);
                }
                else
                {
                    Size ts = TextRenderer.MeasureText(g, text, bf, Size.Empty, TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, text, bf, new Point((int)lx, (int)(r.Y + (bh - ts.Height) / 2f)), ink, TextFormatFlags.NoPadding);
                }

                if (known)
                {
                    int metres = m;
                    hits.Add(new KeyValuePair<RectangleF, Action<MouseButtons>>(r, b => ClickDistance(metres, b)));
                }

                x = r.Right + (tight ? 6 : 8) * s;
            }

            // «Πλήρης ανάλυση ▶» on the right («▶» alone when there is no room).
            bool waiting = Waiting;
            bool late = fullAsked != DateTime.MinValue && !waiting;
            string fullText = smallFull ? (waiting ? "…" : "▶") : (waiting ? SwimLang.T("ετοιμάζεται…") : SwimLang.T("Πλήρης ανάλυση ▶"));
            bool ready = known && !waiting && kind != SwimSensorClicks.KindTurn && clicks.At.Count > 0;
            Font ff = SwimTheme.Ui(9.75f, FontStyle.Bold);
            float fw = smallFull ? Measure(g, "▶", ff) + 28 * s :
                Math.Max(Measure(g, SwimLang.T("Πλήρης ανάλυση ▶"), ff), Measure(g, fullText, ff)) + 32 * s;
            RectangleF full = new RectangleF(Width - 14 * s - fw, top, fw, bh);
            SwimTheme.FillRounded(g, ready ? SwimTheme.AccentDark : SwimTheme.Mix(BarBack, SwimTheme.Raised, 0.6), full, 6);
            using (GraphicsPath path = SwimTheme.Rounded(full, 6))
            using (Pen pen = new Pen(ready ? SwimTheme.Accent : SwimTheme.Mix(BarBack, SwimTheme.Border, 0.7), ready ? 2f * s : 1.2f * s))
                g.DrawPath(pen, path);
            Size fs = TextRenderer.MeasureText(g, fullText, ff, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, fullText, ff, new Point((int)(full.X + (fw - fs.Width) / 2f), (int)(full.Y + (bh - fs.Height) / 2f)),
                ready ? SwimTheme.Text : (waiting ? SwimTheme.Amber : SwimTheme.Faint), TextFormatFlags.NoPadding);
            if (ready)
                hits.Add(new KeyValuePair<RectangleF, Action<MouseButtons>>(full, b => { if (b == MouseButtons.Left) AskFull(); }));

            // Between: what to do, or the speed with the clicks.
            if (!showText)
                return;

            string lineTop, lineBottom;
            Color topInk = SwimTheme.Text;
            if (!known && locating)
            {
                lineTop = SwimLang.T("βρίσκει πού πέφτει το βίντεο στο ρολόι του αισθητήρα…");
                lineBottom = SwimLang.T("λίγα δευτερόλεπτα");
                topInk = SwimTheme.Amber;
            }
            else if (!known)
            {
                lineTop = SwimLang.T("περιμένει το «Όλα μαζί»");
                lineBottom = SwimLang.T("εκεί μπαίνει το βίντεο στο ρολόι του αισθητήρα");
                topInk = SwimTheme.Amber;
            }
            else if (waiting)
            {
                lineTop = SwimLang.T("το νέο «Όλα μαζί» και το PDF γίνονται");
                lineBottom = SwimLang.T("ανοίγει εδώ μόνο του σε ~30 s");
            }
            else if (late)
            {
                lineTop = SwimLang.T("το «Όλα μαζί» δεν ήρθε ακόμα");
                lineBottom = SwimLang.T("είναι ανοιχτό το Kinovea των καμερών;");
                topInk = SwimTheme.Amber;
            }
            else if (kind == SwimSensorClicks.KindTurn)
            {
                // (2.56.14) The times of the turn as soon as their clicks are there: −5 → +15 m and the wall (0) → +15 m.
                double m5 = clicks.TimeAt(-5), w0 = clicks.TimeAt(0), p15 = clicks.TimeAt(15);
                List<string> times = new List<string>();
                if (!double.IsNaN(m5) && !double.IsNaN(p15) && p15 > m5)
                    times.Add(SwimLang.T("−5 → +15 μ.") + " " + (p15 - m5).ToString("0.00", CultureInfo.InvariantCulture) + " s");
                if (!double.IsNaN(w0) && !double.IsNaN(p15) && p15 > w0)
                    times.Add(SwimLang.T("τοίχος → +15 μ.") + " " + (p15 - w0).ToString("0.00", CultureInfo.InvariantCulture) + " s");
                lineTop = times.Count > 0 ? string.Join("  ·  ", times) : SwimLang.T("0 μ. ο τοίχος · τα κλικ κρατιούνται");
                lineBottom = SwimLang.T("η ταχύτητα της στροφής: σε επόμενη έκδοση");
            }
            else if (result.Length > 0)
            {
                lineTop = result;
                lineBottom = resultNote;
            }
            else
            {
                lineTop = SwimLang.T("στο καρέ που το κεφάλι περνά το σημάδι");
                lineBottom = SwimLang.T("← → ένα καρέ · ξανά σε άλλο καρέ: διορθώνεται · δεξί κλικ: σβήνει");
            }

            float textW = full.X - 12 * s - (x + 6 * s);
            if (textW > 60 * s)
            {
                Font tf = SwimTheme.Ui(8.5f, FontStyle.Regular);
                TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
                TextRenderer.DrawText(g, lineTop, tf, new Rectangle((int)(x + 6 * s), (int)(top + 3 * s), (int)textW, (int)(bh / 2f)), topInk, flags);
                TextRenderer.DrawText(g, lineBottom, small, new Rectangle((int)(x + 6 * s), (int)(top + bh / 2f + 2 * s), (int)textW, (int)(bh / 2f)), SwimTheme.Dim, flags);
            }
        }

        private static void Tick(Graphics g, float x, float y, float size, Color color)
        {
            using (Pen pen = new Pen(color, Math.Max(2f, size / 5f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(x, y + size * 0.55f), new PointF(x + size * 0.38f, y + size * 0.9f), new PointF(x + size, y + size * 0.1f) });
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            foreach (KeyValuePair<RectangleF, Action<MouseButtons>> hit in hits.ToList())
            {
                if (hit.Key.Contains(e.Location))
                {
                    try
                    {
                        hit.Value(e.Button);
                    }
                    catch (Exception ex)
                    {
                        log.Error("A click of the bar of the clicks failed.", ex);
                    }

                    return;
                }
            }

            screen.SwimBarClicked();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool over = hits.Any(h => h.Key.Contains(e.Location));
            Cursor want = over ? Cursors.Hand : Cursors.Default;
            if (Cursor != want)
                Cursor = want;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                poll.Stop();
                poll.Dispose();
            }

            base.Dispose(disposing);
        }
        #endregion

        /// <summary>(2.56.0, CI) The bar drawn as it is now at a size, on a picture (states set by the test).</summary>
        internal static Bitmap Drawing(SwimSensorClicks clicks, string kind, double videoAt0, double horn, bool heard, string result, string note, bool waiting, int width, int height)
        {
            SwimClicksBar bar = new SwimClicksBar(null);
            bar.clicks = clicks ?? new SwimSensorClicks { Kind = kind };
            bar.recordedKind = kind;
            bar.videoAt0 = videoAt0;
            bar.horn = horn;
            bar.hornHeard = heard;
            bar.zero = horn;
            bar.result = result ?? "";
            bar.resultNote = note ?? "";
            bar.fullAsked = waiting ? DateTime.UtcNow : DateTime.MinValue;
            bar.Size = new Size(width, height);
            Bitmap bmp = new Bitmap(width, height);
            using (Graphics g = Graphics.FromImage(bmp))
                bar.OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, width, height)));
            bar.Dispose();
            return bmp;
        }
    }
}
