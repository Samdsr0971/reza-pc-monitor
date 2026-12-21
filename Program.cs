using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Text;
using System.Windows.Forms;

namespace RezaPcMonitor
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    class MainForm : Form
    {
        readonly Label cpuModel = MakeLabel(16, true);
        readonly Label cpuUse = MakeLabel(34, true);
        readonly Label cpuTemp = MakeLabel(13, false);
        readonly Label ramInfo = MakeLabel(15, false);
        readonly Label gpuInfo = MakeLabel(15, false);
        readonly ListView procs = new ListView();
        readonly PerformanceCounter cpuCounter =
            new PerformanceCounter("Processor", "% Processor Time", "_Total");
        readonly Timer timer = new Timer { Interval = 1000 };
        string lastReport = "";

        static Label MakeLabel(float size, bool bold)
        {
            return new Label
            {
                AutoSize = true,
                ForeColor = Color.FromArgb(235, 240, 235),
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular)
            };
        }

        Panel Card(string title, params Control[] controls)
        {
            var p = new Panel
            {
                BackColor = Color.FromArgb(21, 26, 28),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(16),
                Margin = new Padding(8),
                Width = 430,
                Height = 150
            };
            var t = new Label
            {
                Text = title,
                ForeColor = Color.FromArgb(195, 255, 0),
                Font = new Font("Segoe UI", 11, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(16, 12)
            };
            p.Controls.Add(t);
            int y = 42;
            foreach (var c in controls)
            {
                c.Location = new Point(16, y);
                c.MaximumSize = new Size(395, 0);
                p.Controls.Add(c);
                y += Math.Max(c.Height, 24) + 6;
            }
            return p;
        }

        public MainForm()
        {
            Text = "Reza PC Monitor v1.0.0";
            Width = 960; Height = 760;
            BackColor = Color.FromArgb(16, 19, 20);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10);

            var title = new Label
            {
                Text = "Reza PC Monitor",
                Font = new Font("Segoe UI", 24, FontStyle.Bold),
                ForeColor = Color.FromArgb(195, 255, 0),
                AutoSize = true,
                Location = new Point(24, 18)
            };
            Controls.Add(title);

            var flow = new FlowLayoutPanel
            {
                Location = new Point(16, 70),
                Width = 920, Height = 330,
                BackColor = Color.Transparent
            };
            flow.Controls.Add(Card("CPU", cpuModel, cpuUse, cpuTemp));
            flow.Controls.Add(Card("RAM", ramInfo));
            flow.Controls.Add(Card("GPU", gpuInfo));
            Controls.Add(flow);

            procs.Location = new Point(24, 415);
            procs.Width = 895; procs.Height = 240;
            procs.View = View.Details;
            procs.FullRowSelect = true;
            procs.BackColor = Color.FromArgb(21, 26, 28);
            procs.ForeColor = Color.FromArgb(235, 240, 235);
            procs.Columns.Add("Process", 340);
            procs.Columns.Add("PID", 90);
            procs.Columns.Add("Memory (MB)", 160);
            procs.Columns.Add("Threads", 110);
            Controls.Add(procs);

            var export = new Button
            {
                Text = "Export Report",
                Location = new Point(24, 672),
                Width = 180, Height = 42,
                BackColor = Color.FromArgb(195, 255, 0),
                ForeColor = Color.Black,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 11, FontStyle.Bold)
            };
            export.Click += ExportReport;
            Controls.Add(export);

            var note = new Label
            {
                Text = "Local monitor only. It does not give Muse official access to this PC.",
                ForeColor = Color.FromArgb(150, 160, 155),
                AutoSize = true,
                Location = new Point(225, 685)
            };
            Controls.Add(note);

            cpuModel.Text = QueryOne("SELECT Name FROM Win32_Processor", "Name") ?? "CPU";
            gpuInfo.Text = QueryOne("SELECT Name FROM Win32_VideoController", "Name") ?? "GPU";
            cpuCounter.NextValue();
            timer.Tick += (s, e) => RefreshData();
            timer.Start();
            RefreshData();
        }

        static string QueryOne(string wql, string prop)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(wql))
                foreach (ManagementObject o in searcher.Get())
                {
                    var v = o[prop];
                    if (v != null) return v.ToString().Trim();
                }
            }
            catch { }
            return null;
        }

        string CpuTemperature()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(
                    @"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                foreach (ManagementObject o in s.Get())
                {
                    double kelvin = Convert.ToDouble(o["CurrentTemperature"]) / 10.0;
                    double c = kelvin - 273.15;
                    if (c > 0 && c < 130) return c.ToString("0") + " °C";
                }
            }
            catch { }
            return "Temperature: not available on this PC";
        }

        void RefreshData()
        {
            try
            {
                float use = cpuCounter.NextValue();
                cpuUse.Text = use.ToString("0") + " %";
                cpuTemp.Text = CpuTemperature();

                ulong totalKb = 0, freeKb = 0;
                using (var s = new ManagementObjectSearcher(
                    "SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem"))
                foreach (ManagementObject o in s.Get())
                {
                    totalKb = Convert.ToUInt64(o["TotalVisibleMemorySize"]);
                    freeKb = Convert.ToUInt64(o["FreePhysicalMemory"]);
                }
                double totalGb = totalKb / 1048576.0;
                double usedGb = (totalKb - freeKb) / 1048576.0;
                ramInfo.Text = string.Format("{0:0.0} GB used / {1:0.0} GB total", usedGb, totalGb);

                var list = new List<Process>(Process.GetProcesses());
                list.Sort((a, b) =>
                {
                    try { return b.WorkingSet64.CompareTo(a.WorkingSet64); }
                    catch { return 0; }
                });
                procs.BeginUpdate();
                procs.Items.Clear();
                var sb = new StringBuilder();
                sb.AppendLine("Reza PC Monitor Report");
                sb.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("CPU: " + cpuModel.Text);
                sb.AppendLine("CPU usage: " + cpuUse.Text);
                sb.AppendLine(cpuTemp.Text);
                sb.AppendLine("RAM: " + ramInfo.Text);
                sb.AppendLine("GPU: " + gpuInfo.Text);
                sb.AppendLine();
                sb.AppendLine("Top processes by memory:");
                int shown = 0;
                foreach (var p in list)
                {
                    if (shown >= 15) break;
                    try
                    {
                        double mb = p.WorkingSet64 / 1048576.0;
                        var item = new ListViewItem(p.ProcessName);
                        item.SubItems.Add(p.Id.ToString());
                        item.SubItems.Add(mb.ToString("0"));
                        item.SubItems.Add(p.Threads.Count.ToString());
                        procs.Items.Add(item);
                        sb.AppendLine(string.Format("{0}  PID {1}  {2:0} MB", p.ProcessName, p.Id, mb));
                        shown++;
                    }
                    catch { }
                }
                procs.EndUpdate();
                lastReport = sb.ToString();
            }
            catch { }
        }

        void ExportReport(object sender, EventArgs e)
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Filter = "Text report (*.txt)|*.txt";
                dlg.FileName = "Reza-PC-Report.txt";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    File.WriteAllText(dlg.FileName, lastReport, Encoding.UTF8);
                    MessageBox.Show("Report saved.", "Reza PC Monitor");
                }
            }
        }
    }
}
