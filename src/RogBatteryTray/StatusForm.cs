using System;
using System.Drawing;
using System.Windows.Forms;

namespace RogBatteryTray
{
    internal sealed class StatusForm : Form
    {
        private readonly Label deviceLabel;
        private readonly Label percentLabel;
        private readonly Label detailLabel;
        private readonly Label updatedLabel;
        private readonly Button refreshButton;
        private readonly NumericUpDown thresholdBox;
        private readonly CheckBox startupBox;
        private readonly Action refreshAction;
        private readonly Action<int> thresholdAction;
        private readonly Action<bool> startupAction;

        public StatusForm(
            Action refreshAction,
            Action<int> thresholdAction,
            Action<bool> startupAction,
            int threshold)
        {
            this.refreshAction = refreshAction;
            this.thresholdAction = thresholdAction;
            this.startupAction = startupAction;

            Text = "Peripheral Battery";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            ClientSize = new Size(390, 248);
            BackColor = Color.FromArgb(246, 247, 249);
            Font = new Font("Segoe UI", 9f);

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(18);
            root.ColumnCount = 2;
            root.RowCount = 5;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            Controls.Add(root);

            deviceLabel = new Label();
            deviceLabel.AutoSize = false;
            deviceLabel.Dock = DockStyle.Fill;
            deviceLabel.Font = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
            deviceLabel.ForeColor = Color.FromArgb(32, 36, 42);
            deviceLabel.Text = "Looking for ROG mouse";
            root.Controls.Add(deviceLabel, 0, 0);
            root.SetColumnSpan(deviceLabel, 2);

            percentLabel = new Label();
            percentLabel.AutoSize = false;
            percentLabel.Dock = DockStyle.Fill;
            percentLabel.Font = new Font("Segoe UI Light", 34f);
            percentLabel.ForeColor = Color.FromArgb(31, 111, 83);
            percentLabel.Text = "--%";
            percentLabel.TextAlign = ContentAlignment.MiddleLeft;
            root.Controls.Add(percentLabel, 0, 1);

            refreshButton = new Button();
            refreshButton.Text = "Refresh";
            refreshButton.Dock = DockStyle.Fill;
            refreshButton.Margin = new Padding(4, 14, 0, 14);
            refreshButton.Click += delegate { refreshAction(); };
            root.Controls.Add(refreshButton, 1, 1);

            detailLabel = new Label();
            detailLabel.AutoSize = false;
            detailLabel.Dock = DockStyle.Fill;
            detailLabel.ForeColor = Color.FromArgb(80, 86, 94);
            detailLabel.Text = "2.4 GHz receiver";
            root.Controls.Add(detailLabel, 0, 2);
            root.SetColumnSpan(detailLabel, 2);

            updatedLabel = new Label();
            updatedLabel.AutoSize = false;
            updatedLabel.Dock = DockStyle.Fill;
            updatedLabel.ForeColor = Color.FromArgb(112, 118, 126);
            updatedLabel.Text = "Not checked yet";
            root.Controls.Add(updatedLabel, 0, 3);
            root.SetColumnSpan(updatedLabel, 2);

            FlowLayoutPanel options = new FlowLayoutPanel();
            options.Dock = DockStyle.Fill;
            options.FlowDirection = FlowDirection.LeftToRight;
            options.WrapContents = false;
            root.Controls.Add(options, 0, 4);
            root.SetColumnSpan(options, 2);

            Label thresholdLabel = new Label();
            thresholdLabel.Text = "Low alert";
            thresholdLabel.AutoSize = true;
            thresholdLabel.Margin = new Padding(0, 10, 6, 0);
            options.Controls.Add(thresholdLabel);

            thresholdBox = new NumericUpDown();
            thresholdBox.Minimum = 5;
            thresholdBox.Maximum = 50;
            thresholdBox.Increment = 5;
            thresholdBox.Value = Math.Max(5, Math.Min(50, threshold));
            thresholdBox.Width = 48;
            thresholdBox.TextAlign = HorizontalAlignment.Right;
            thresholdBox.Margin = new Padding(0, 6, 18, 0);
            thresholdBox.ValueChanged += delegate
            {
                this.thresholdAction((int)thresholdBox.Value);
            };
            options.Controls.Add(thresholdBox);

            Label percentSignLabel = new Label();
            percentSignLabel.Text = "%";
            percentSignLabel.AutoSize = true;
            percentSignLabel.Margin = new Padding(0, 9, 18, 0);
            options.Controls.Add(percentSignLabel);

            startupBox = new CheckBox();
            startupBox.Text = "Start at login";
            startupBox.AutoSize = true;
            startupBox.Margin = new Padding(0, 8, 0, 0);
            startupBox.CheckedChanged += delegate
            {
                this.startupAction(startupBox.Checked);
            };
            options.Controls.Add(startupBox);

            FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (args.CloseReason == CloseReason.UserClosing)
                {
                    args.Cancel = true;
                    Hide();
                }
            };

            startupBox.Checked = StartupManager.IsEnabled();
        }

        public void UpdateResult(
            BatteryResult result,
            int lastPercent,
            int threshold)
        {
            if (result.Status == BatteryStatus.Success)
            {
                deviceLabel.Text = result.DeviceName;
                percentLabel.Text = result.Percent + "%";
                percentLabel.ForeColor = result.Percent <= threshold
                    ? Color.FromArgb(187, 54, 54)
                    : result.Charging
                        ? Color.FromArgb(31, 104, 154)
                        : Color.FromArgb(31, 111, 83);
                detailLabel.Text = "2.4 GHz  |  " +
                    (result.Charging ? "Charging" : "On battery") +
                    "  |  " + result.Millivolts + " mV";
                updatedLabel.Text = "Updated " +
                    result.UpdatedAt.ToString("HH:mm:ss");
            }
            else
            {
                if (!string.IsNullOrEmpty(result.DeviceName))
                {
                    deviceLabel.Text = result.DeviceName;
                }

                if (lastPercent >= 0)
                {
                    percentLabel.Text = lastPercent + "%";
                    percentLabel.ForeColor = Color.FromArgb(112, 118, 126);
                }
                else
                {
                    percentLabel.Text = "--%";
                    percentLabel.ForeColor = Color.FromArgb(112, 118, 126);
                }

                detailLabel.Text = result.Status == BatteryStatus.MouseAsleep
                    ? "Mouse asleep or unavailable"
                    : "Not connected";
                updatedLabel.Text = result.Detail;
            }
        }
    }
}
