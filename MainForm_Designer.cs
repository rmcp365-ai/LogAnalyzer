namespace LogAnalyzer
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;
        protected override void Dispose(bool disposing) { if (disposing && components != null) components.Dispose(); base.Dispose(disposing); }
        private void InitializeComponent()
        { this.pnlSidebar = new System.Windows.Forms.Panel(); this.pnlTopBar = new System.Windows.Forms.Panel();
            this.pnlStatusBar = new System.Windows.Forms.Panel(); this.pnlContent = new System.Windows.Forms.Panel();
            this.txtSearch = new System.Windows.Forms.TextBox(); this.lblTimeRange = new System.Windows.Forms.Label();
            this.SuspendLayout();
            this.pnlSidebar.BackColor = System.Drawing.Color.FromArgb(10, 11, 18); this.pnlSidebar.Dock = System.Windows.Forms.DockStyle.Left; this.pnlSidebar.Size = new System.Drawing.Size(170, 761);
            this.pnlTopBar.BackColor = System.Drawing.Color.FromArgb(18, 20, 30); this.pnlTopBar.Controls.Add(this.lblTimeRange); this.pnlTopBar.Controls.Add(this.txtSearch);
            this.pnlTopBar.Dock = System.Windows.Forms.DockStyle.Top; this.pnlTopBar.Location = new System.Drawing.Point(170, 0); this.pnlTopBar.Size = new System.Drawing.Size(1414, 80);
            this.pnlStatusBar.BackColor = System.Drawing.Color.FromArgb(18, 20, 30); this.pnlStatusBar.Dock = System.Windows.Forms.DockStyle.Bottom; this.pnlStatusBar.Size = new System.Drawing.Size(1414, 26);
            this.pnlContent.BackColor = System.Drawing.Color.FromArgb(12, 13, 20); this.pnlContent.Dock = System.Windows.Forms.DockStyle.Fill;
            this.txtSearch.BackColor = System.Drawing.Color.FromArgb(14, 16, 26); this.txtSearch.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.txtSearch.Font = new System.Drawing.Font("Segoe UI", 9F); this.txtSearch.ForeColor = System.Drawing.Color.FromArgb(235, 238, 245);
            this.txtSearch.Location = new System.Drawing.Point(16, 12); this.txtSearch.Size = new System.Drawing.Size(210, 23);
            this.lblTimeRange.AutoSize = true; this.lblTimeRange.BackColor = System.Drawing.Color.Transparent;
            this.lblTimeRange.Font = new System.Drawing.Font("Segoe UI", 8F); this.lblTimeRange.ForeColor = System.Drawing.Color.FromArgb(100, 108, 136);
            this.lblTimeRange.Location = new System.Drawing.Point(860, 18); this.lblTimeRange.Visible = false;
            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F); this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.BackColor = System.Drawing.Color.FromArgb(12, 13, 20); this.ClientSize = new System.Drawing.Size(1674, 811);
            this.Controls.Add(this.pnlContent); this.Controls.Add(this.pnlStatusBar); this.Controls.Add(this.pnlTopBar); this.Controls.Add(this.pnlSidebar);
            this.DoubleBuffered = true; this.Font = new System.Drawing.Font("Segoe UI", 9F); this.KeyPreview = true;
            this.MinimumSize = new System.Drawing.Size(1100, 600); this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen; this.Text = "LogAnalyzer";
            this.pnlTopBar.ResumeLayout(false); this.pnlTopBar.PerformLayout(); this.ResumeLayout(false); }
        private System.Windows.Forms.Panel pnlSidebar, pnlTopBar, pnlStatusBar, pnlContent;
        private System.Windows.Forms.TextBox txtSearch; private System.Windows.Forms.Label lblTimeRange;
    }
}
