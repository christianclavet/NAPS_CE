using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using NAPS2.Config;
using NAPS2.Lang.Resources;
using NAPS2.Logging;
using NAPS2.Scan.Twain;
using NAPS2.Util;

namespace NAPS2.WinForms
{
    partial class FAbout : FormBase
    {
        public FAbout(AppConfigManager appConfigManager)
        {
            RestoreFormState = false;
            InitializeComponent();
            labelProductName.Text = AssemblyProduct;
            labelVersion.Text = String.Format(MiscResources.Version, AssemblyVersion);

            // Some of the localization tools I use don't handle line breaks consistently.
            // This compensates by replacing "\n" with actual line breaks. --Ben
            labelCopyright.Text = labelCopyright.Text.Replace("\\n", "\n");
            cbTwainLog.Text = MiscResources.TwainLogEnable;
            linkTwainLog.Text = MiscResources.TwainLogOpenFolder;
            cbTwainLog.Checked = TwainLog.Enabled;
            // Grow the form to fit the copyright text if necessary
            Width = Math.Max(Width, labelCopyright.Right + 25);

            if (appConfigManager.Config.HideDonateButton)
            {
                btnDonate.Visible = false;
            }
        }

        protected override void OnLoad(object sender, EventArgs eventArgs)
        {
            new LayoutManager(this)
                .Bind(logoPictureBox)
                    .TopTo(() => Height / 2)
                .Activate();
        }

#region Assembly Attribute Accessors

        private static string GetAssemblyAttributeValue<T>(Func<T, string> selector)
        {
            object[] attributes = Assembly.GetEntryAssembly().GetCustomAttributes(typeof(T), false);
            if (attributes.Length == 0)
            {
                return "";
            }
            return selector((T)attributes[0]);
        }

        public string AssemblyTitle
        {
            get
            {
                string title = GetAssemblyAttributeValue<AssemblyTitleAttribute>(x => x.Title);
                if (string.IsNullOrEmpty(title))
                {
                    title = Path.GetFileNameWithoutExtension(Assembly.GetEntryAssembly().CodeBase);
                }
                return title;
            }
        }

        public string AssemblyVersion => Assembly.GetEntryAssembly().GetName().Version.ToString();

        public string AssemblyDescription => GetAssemblyAttributeValue<AssemblyDescriptionAttribute>(x => x.Description);

        public string AssemblyProduct => GetAssemblyAttributeValue<AssemblyProductAttribute>(x => x.Product);

        public string AssemblyCopyright => GetAssemblyAttributeValue<AssemblyCopyrightAttribute>(x => x.Copyright);

        public string AssemblyCompany => GetAssemblyAttributeValue<AssemblyCompanyAttribute>(x => x.Company);

#endregion

        private void linkLabel1_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            Process.Start(linkLabel1.Text);
        }

        private void linkLabel2_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            Process.Start(linkLabel2.Text);
        }

        private void btnDonate_Click(object sender, EventArgs e)
        {
            Process.Start("https://www.naps2.com/donate");
        }

        private void linkLabel3_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            Process.Start("http://www.tactgroup.com");
        }

        private void cbTwainLog_CheckedChanged(object sender, EventArgs e)
        {
            if (cbTwainLog.Checked == TwainLog.Enabled)
            {
                return;
            }
            try
            {
                TwainLog.Enabled = cbTwainLog.Checked;
            }
            catch (Exception ex)
            {
                Log.ErrorException("Could not change the TWAIN log option.", ex);
                MessageBox.Show(ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cbTwainLog.Checked = TwainLog.Enabled;
            }
        }

        private void linkTwainLog_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            // The file is selected in its folder once it exists, ready to be sent
            Process.Start("explorer.exe", File.Exists(TwainLog.LogPath) ? $"/select,\"{TwainLog.LogPath}\"" : $"\"{Paths.AppData}\"");
        }

        private void label4_Click(object sender, EventArgs e)
        {

        }

        private void label3_Click(object sender, EventArgs e)
        {

        }

        private void label2_Click(object sender, EventArgs e)
        {

        }

        private void label1_Click(object sender, EventArgs e)
        {

        }
    }
}
