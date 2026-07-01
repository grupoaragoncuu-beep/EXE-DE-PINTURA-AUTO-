using System;
using System.Drawing;
using System.Windows.Forms;

namespace Comm_Paint_Arduino
{
    public class FormMixC : Form
    {
        private readonly Timer _t = new Timer();
        private TimeSpan _remaining;
        private readonly Label _lbl;

        public FormMixC(TimeSpan duration)
        {
            _remaining = duration;

            Text = "Mezcla Parte C";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(260, 120);

            var title = new Label
            {
                Text = "Mezcla Parte C",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Top,
                Height = 35,
                Font = new Font("Segoe UI", 12, FontStyle.Bold)
            };

            _lbl = new Label
            {
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 24, FontStyle.Bold)
            };

            Controls.Add(_lbl);
            Controls.Add(title);

            _t.Interval = 1000;
            _t.Tick += (s, e) =>
            {
                _remaining = _remaining.Subtract(TimeSpan.FromSeconds(1));
                if (_remaining <= TimeSpan.Zero)
                {
                    _lbl.Text = "00:00";
                    _t.Stop();
                    MessageBox.Show("⏱ Mezcla Parte C finalizada.", "Listo",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Close();
                    return;
                }

                _lbl.Text = $"{(int)_remaining.TotalMinutes:00}:{_remaining.Seconds:00}";
            };

            UpdateLabel();
            _t.Start();
        }

        private void UpdateLabel()
        {
            _lbl.Text = $"{(int)_remaining.TotalMinutes:00}:{_remaining.Seconds:00}";
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _t.Stop(); _t.Dispose(); } catch { }
            base.OnFormClosed(e);
        }
    }
}
