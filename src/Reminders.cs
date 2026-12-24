// Reminder dialog (set a time) and reminder pop-up (shown when it is due).
using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace DeskNotes
{
    class ReminderDialog : Form
    {
        public DateTime When { get; private set; }
        public string ReminderText { get { return text.Text.Trim(); } }

        readonly TextBox text;
        readonly DateTimePicker date, time;
        readonly Label error;

        public ReminderDialog(string prefill)
        {
            Text = "Set a reminder";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);
            ClientSize = new Size(UI.S(380), UI.S(236));

            var about = new Label { Text = "Remind me about", AutoSize = true, Location = new Point(UI.S(16), UI.S(14)) };
            text = new TextBox { Text = prefill, Location = new Point(UI.S(16), UI.S(36)), Width = UI.S(348) };

            var whenLabel = new Label { Text = "When", AutoSize = true, Location = new Point(UI.S(16), UI.S(72)) };
            var quick = new[] {
                QuickButton("In 15 min", () => DateTime.Now.AddMinutes(15), 0),
                QuickButton("In 1 hour", () => DateTime.Now.AddHours(1), 1),
                QuickButton("Tomorrow 9 am", () => DateTime.Today.AddDays(1).AddHours(9), 2) };

            // Default for the pickers: the next half hour, at least 30 minutes away.
            DateTime start = DateTime.Now.AddMinutes(30);
            start = start.Date.AddHours(start.Hour).AddMinutes(start.Minute < 30 ? 30 : 60);
            date = new DateTimePicker
            {
                Format = DateTimePickerFormat.Short, Value = start,
                Location = new Point(UI.S(16), UI.S(134)), Width = UI.S(160)
            };
            time = new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom, CustomFormat = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern,
                ShowUpDown = true, Value = start, Location = new Point(UI.S(184), UI.S(134)), Width = UI.S(120)
            };

            error = new Label { AutoSize = true, ForeColor = Color.FromArgb(180, 30, 30), Location = new Point(UI.S(16), UI.S(168)) };

            var ok = new Button { Text = "Set reminder", Size = new Size(UI.S(112), UI.S(30)), Location = new Point(UI.S(152), UI.S(194)) };
            var cancel = new Button { Text = "Cancel", Size = new Size(UI.S(96), UI.S(30)), Location = new Point(UI.S(268), UI.S(194)), DialogResult = DialogResult.Cancel };
            ok.Click += delegate { Accept(date.Value.Date + time.Value.TimeOfDay); };

            Controls.AddRange(new Control[] { about, text, whenLabel, date, time, error, ok, cancel });
            Controls.AddRange(quick);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        Button QuickButton(string label, Func<DateTime> when, int index)
        {
            var b = new Button
            {
                Text = label, Size = new Size(UI.S(112), UI.S(30)),
                Location = new Point(UI.S(16) + index * UI.S(118), UI.S(94))
            };
            b.Click += delegate { Accept(when()); };
            return b;
        }

        void Accept(DateTime t)
        {
            t = new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0);
            if (t <= DateTime.Now)
            {
                error.Text = "Pick a time in the future.";
                return;
            }
            When = t;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    // Small card in the bottom-right corner. Stays until you act on it.
    class ReminderPopup : Form
    {
        readonly App app;
        readonly NoteForm note;
        readonly ReminderData reminder;

        public ReminderPopup(App app, NoteForm note, ReminderData reminder, bool missed)
        {
            this.app = app;
            this.note = note;
            this.reminder = reminder;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Text = "DeskNotes reminder";

            Color body = Palette.BodyOf(note.Data.Color), head = Palette.HeaderOf(note.Data.Color);
            BackColor = body;
            int w = UI.S(340), pad = UI.S(14);

            var header = new Label
            {
                Text = "\uEA8F", Font = new Font("Segoe MDL2 Assets", 10f), ForeColor = Color.FromArgb(196, 92, 0),
                BackColor = head, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(0, 0, UI.S(36), UI.S(30))
            };
            var when = new Label
            {
                Text = (missed ? "Missed reminder \u00b7 " : "Reminder \u00b7 ") + ReminderData.Friendly(reminder.When()),
                Font = new Font("Segoe UI Semibold", 9.5f), ForeColor = UI.Ink, BackColor = head,
                AutoSize = false, TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(UI.S(36), 0, w - UI.S(36), UI.S(30))
            };

            var textFont = new Font("Segoe UI Semibold", 11.5f);
            int textW = w - 2 * pad;
            Size textSize = TextRenderer.MeasureText(reminder.Text, textFont, new Size(textW, int.MaxValue), TextFormatFlags.WordBreak);
            int textH = Math.Min(textSize.Height, UI.S(90));
            var body1 = new Label
            {
                Text = reminder.Text, Font = textFont, ForeColor = UI.Ink, AutoSize = false, AutoEllipsis = true, UseMnemonic = false,
                Bounds = new Rectangle(pad, UI.S(30) + UI.S(10), textW, textH)
            };
            int y = body1.Bottom + UI.S(2);

            Controls.AddRange(new Control[] { header, when, body1 });

            string noteTitle = note.Title();
            if (noteTitle != reminder.Text)
            {
                var from = new Label
                {
                    Text = "In: " + noteTitle, ForeColor = Color.FromArgb(110, 110, 110), AutoSize = false, AutoEllipsis = true,
                    UseMnemonic = false, Font = new Font("Segoe UI", 9f), Bounds = new Rectangle(pad, y, textW, UI.S(20))
                };
                Controls.Add(from);
                y = from.Bottom;
            }
            y += UI.S(10);

            // Buttons, right-aligned: [Tick off] [Snooze 10 min] [Open note] [Dismiss]
            var buttons = new System.Collections.Generic.List<Button>();
            if (note.HasOpenTask(reminder.Text)) buttons.Add(MakeButton("Tick off", head, () => { note.TickTask(reminder.Text); Close(); }));
            buttons.Add(MakeButton("Snooze 10 min", head, () => { app.Snooze(note, reminder, 10); Close(); }));
            buttons.Add(MakeButton("Open note", head, () => { app.Reveal(note); if (note.Data.Folded) note.SetFolded(false); Close(); }));
            buttons.Add(MakeButton("Dismiss", head, Close));
            // Widen the card if the buttons need more room than the text.
            int needed = buttons.Sum(b => b.Width) + UI.S(6) * (buttons.Count - 1) + 2 * pad;
            if (needed > w)
            {
                int extra = needed - w;
                w = needed;
                when.Width += extra;
                foreach (Control c in Controls) if (c is Label && c != header && c != when) c.Width += extra;
            }
            int x = w - pad, bh = UI.S(28);
            for (int i = buttons.Count - 1; i >= 0; i--)
            {
                var b = buttons[i];
                x -= b.Width;
                b.Location = new Point(x, y);
                x -= UI.S(6);
                Controls.Add(b);
            }
            ClientSize = new Size(w, y + bh + pad);
        }

        Button MakeButton(string label, Color head, Action click)
        {
            var b = new Button
            {
                Text = label, FlatStyle = FlatStyle.Flat, BackColor = head, ForeColor = UI.Ink,
                Font = new Font("Segoe UI", 9f), Cursor = Cursors.Hand, UseMnemonic = false
            };
            b.FlatAppearance.BorderColor = UI.Blend(head, Color.Black, 0.2f);
            b.FlatAppearance.MouseOverBackColor = UI.Blend(head, Color.Black, 0.08f);
            b.Size = new Size(TextRenderer.MeasureText(label, b.Font).Width + UI.S(18), UI.S(28));
            b.Click += delegate { click(); };
            return b;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80 | 0x08000000; // tool window; don't take focus from what you're doing
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int round = 2;
            Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
            Color c = UI.Blend(Palette.HeaderOf(note.Data.Color), Color.Black, 0.25f);
            int v = c.R | (c.G << 8) | (c.B << 16);
            Native.DwmSetWindowAttribute(Handle, 34, ref v, 4);
        }
    }
}
