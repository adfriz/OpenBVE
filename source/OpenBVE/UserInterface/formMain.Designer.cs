namespace OpenBve {
    partial class formMain {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing) {
            if (disposing && (components != null)) {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent() {
            this.components = new System.ComponentModel.Container();
            this.panelStart = new System.Windows.Forms.Panel();
            this.panelOptions = new System.Windows.Forms.Panel();
            this.panelReview = new System.Windows.Forms.Panel();
            this.timerEvents = new System.Windows.Forms.Timer(this.components);
            this.panelControls = new System.Windows.Forms.Panel();
            this.panelPackages = new System.Windows.Forms.Panel();
            this.panelStart.SuspendLayout();
            this.panelOptions.SuspendLayout();
            this.panelReview.SuspendLayout();
            this.panelControls.SuspendLayout();
            this.panelPackages.SuspendLayout();
            this.SuspendLayout();
            // 
            // panelStart
            // 
            this.panelStart.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom) 
            | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.panelStart.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(229)))), ((int)(((byte)(229)))), ((int)(((byte)(255)))));
            this.panelStart.Location = new System.Drawing.Point(160, 0);
            this.panelStart.Name = "panelStart";
            this.panelStart.Size = new System.Drawing.Size(699, 661);
            this.panelStart.TabIndex = 7;
            // 
            // panelOptions
            // 
            this.panelOptions.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom) 
            | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.panelOptions.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(243)))), ((int)(((byte)(255)))), ((int)(((byte)(243)))));
            this.panelOptions.Location = new System.Drawing.Point(160, 0);
            this.panelOptions.Name = "panelOptions";
            this.panelOptions.Size = new System.Drawing.Size(699, 661);
            this.panelOptions.TabIndex = 0;
            // 
            // panelReview
            // 
            this.panelReview.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom) 
            | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.panelReview.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(255)))), ((int)(((byte)(243)))), ((int)(((byte)(243)))));
            this.panelReview.Location = new System.Drawing.Point(160, 0);
            this.panelReview.Name = "panelReview";
            this.panelReview.Size = new System.Drawing.Size(699, 661);
            this.panelReview.TabIndex = 10;
            // 
            // timerEvents
            // 
            this.timerEvents.Enabled = true;
            this.timerEvents.Tick += new System.EventHandler(this.timerEvents_Tick);
            // 
            // panelControls
            // 
            this.panelControls.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom) 
            | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.panelControls.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(255)))), ((int)(((byte)(247)))), ((int)(((byte)(230)))));
            this.panelControls.Location = new System.Drawing.Point(160, 0);
            this.panelControls.Name = "panelControls";
            this.panelControls.Size = new System.Drawing.Size(699, 661);
            this.panelControls.TabIndex = 13;
            // 
            // panelPackages
            // 
            this.panelPackages.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom) 
            | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.panelPackages.BackColor = System.Drawing.Color.Gainsboro;
            this.panelPackages.Location = new System.Drawing.Point(160, 0);
            this.panelPackages.Name = "panelPackages";
            this.panelPackages.Size = new System.Drawing.Size(699, 661);
            this.panelPackages.TabIndex = 14;
            // 
            // formMain
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            this.BackColor = System.Drawing.Color.White;
            this.ClientSize = new System.Drawing.Size(859, 661);
            this.Controls.Add(this.panelOptions);
            this.Controls.Add(this.panelPackages);
            this.Controls.Add(this.panelStart);
            this.Controls.Add(this.panelControls);
            this.Controls.Add(this.panelReview);
            this.KeyPreview = true;
            this.Name = "formMain";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "OpenBVE";
            this.Load += new System.EventHandler(this.formMain_Load);
            this.Shown += new System.EventHandler(this.formMain_Shown);
            this.Resize += new System.EventHandler(this.formMain_Resize);
            this.panelStart.ResumeLayout(false);
            this.panelStart.PerformLayout();
            this.panelOptions.ResumeLayout(false);
            this.panelOptions.PerformLayout();
            this.panelReview.ResumeLayout(false);
            this.panelReview.PerformLayout();
            this.panelControls.ResumeLayout(false);
            this.panelControls.PerformLayout();
            this.panelPackages.ResumeLayout(false);
            this.panelPackages.PerformLayout();
            this.ResumeLayout(false);

        }
        #endregion

        private System.Windows.Forms.Panel panelStart;
        private System.Windows.Forms.Panel panelOptions;
        private System.Windows.Forms.Panel panelReview;
        private System.Windows.Forms.Timer timerEvents;
        private System.Windows.Forms.Panel panelControls;
        private System.Windows.Forms.Panel panelPackages;
	}
}
