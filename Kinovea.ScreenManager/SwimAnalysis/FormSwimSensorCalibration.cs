#region License
/*
Copyright © Kinovea contributors. Swim race analysis module.
This file is part of Kinovea and is distributed under the terms of the GNU General Public License v2.
*/
#endregion
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (2.55.0) The calibration of the accelerometer of the motion sensor, once for each sensor: it records while it is laid still on
    /// each of its six sides, then its zero and its scale come out of those poses (SwimSensorAttempts). One window at a time.
    /// </summary>
    public sealed class FormSwimSensorCalibration : Form
    {
        private static FormSwimSensorCalibration open;
        private readonly Label status;
        private readonly Button start;
        private readonly Button end;
        private readonly Timer timer = new Timer { Interval = 250 };
        private DateTime startedAt = DateTime.MinValue;

        public static void ShowWindow(IWin32Window owner)
        {
            if (open != null && !open.IsDisposed)
            {
                open.Activate();
                return;
            }

            open = new FormSwimSensorCalibration();
            open.Show(owner);
        }

        private FormSwimSensorCalibration()
        {
            Text = SwimLang.T("Βαθμονόμηση του αισθητήρα");
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(500, 270);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;

            Label steps = new Label
            {
                AutoSize = false,
                Location = new Point(14, 12),
                Size = new Size(472, 130),
                Text = SwimLang.T("Μία φορά για κάθε αισθητήρα: διορθώνει το μηδέν και την κλίμακα του επιταχυνσιόμετρου, για πιο ακριβή ταχύτητα.") + "\n\n" +
                    SwimLang.T("1. Πάτα «Ξεκίνα» (ο αισθητήρας ανοιχτός, κοντά στον υπολογιστή).") + "\n" +
                    SwimLang.T("2. Ακούμπησέ τον σε ένα τραπέζι και άφησέ τον ακίνητο 3 δευτερόλεπτα σε κάθε μία από τις 6 πλευρές του: πάνω, κάτω και τις 4 πλάγιες.") + "\n" +
                    SwimLang.T("3. Πάτα «Τέλος»: η καταγραφή κατεβαίνει και βγαίνει η διόρθωση.")
            };
            status = new Label { AutoSize = false, Location = new Point(14, 150), Size = new Size(472, 66), ForeColor = Color.FromArgb(20, 90, 140) };
            start = new Button { Text = SwimLang.T("Ξεκίνα"), Location = new Point(14, 228), Width = 110 };
            end = new Button { Text = SwimLang.T("Τέλος"), Location = new Point(132, 228), Width = 110, Enabled = false };
            Button close = new Button { Text = SwimLang.T("Κλείσιμο"), Location = new Point(386, 228), Width = 100, DialogResult = DialogResult.Cancel };
            Controls.AddRange(new Control[] { steps, status, start, end, close });
            CancelButton = close;

            start.Click += (s, e) =>
            {
                if (!SwimSensorAttempts.StartCalibration())
                {
                    status.Text = SwimLang.T("Όχι τώρα: ο αισθητήρας γράφει μια εγγραφή των καμερών ή βαθμονομείται ήδη.");
                    return;
                }

                startedAt = DateTime.UtcNow;
                UpdateState(SwimSensorAttempts.CalibrationText);
            };
            end.Click += (s, e) =>
            {
                end.Enabled = false;
                SwimSensorAttempts.EndCalibration();
            };
            close.Click += (s, e) => Close();
            timer.Tick += (s, e) => UpdateState(null);
            SwimSensorAttempts.Changed += Sensor_Changed;
            timer.Start();
            UpdateState(null);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SwimSensorAttempts.Changed -= Sensor_Changed;
            timer.Stop();
            timer.Dispose();
            if (open == this)
                open = null;

            base.OnFormClosed(e);
        }

        private void Sensor_Changed()
        {
            try
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(new Action(() => UpdateState(null)));
            }
            catch (InvalidOperationException)
            {
            }
        }

        /// <summary>The buttons and the line of the state as the calibration goes (with its seconds while it records).</summary>
        private void UpdateState(string text)
        {
            bool busy = SwimSensorAttempts.Calibrating;
            bool recording = busy && SwimSensorAttempts.Stage == SwimSensorStage.Recording;
            start.Enabled = !busy;
            end.Enabled = recording;
            string now = text ?? SwimSensorAttempts.CalibrationText;
            if (recording && startedAt != DateTime.MinValue)
                now += "   " + ((int)(DateTime.UtcNow - startedAt).TotalSeconds).ToString() + " s";

            if (status.Text != now)
                status.Text = now;
        }
    }
}
