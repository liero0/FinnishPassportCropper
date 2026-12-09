using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace FinnishPassportCropper
{
    public class MainForm : Form
    {
        private const double AspectRatio = 36.0 / 47.0; // Width / Height
        private const int DigitalWidth = 500;
        private const int DigitalHeight = 653;
        private const int MaxDigitalBytes = 250 * 1024;

        private Bitmap _sourceImage;
        private RectangleF _cropRect; // In source image pixel coordinates

        private bool _isDraggingMove;
        private bool _isDraggingResize;
        private PointF _lastMouseImgPt;
        private float _viewScale = 1.0f;
        private PointF _viewOffset = PointF.Empty;

        private readonly Panel _canvasPanel;
        private readonly Panel _controlPanel;
        private readonly Button _btnOpen;
        private readonly Button _btnCenter;
        private readonly Button _btnRotLeft;
        private readonly Button _btnRotRight;
        private readonly Button _btnRot180;
        private readonly Button _btnSaveDigital;
        private readonly TrackBar _trackScale;
        private readonly TrackBar _trackX;
        private readonly TrackBar _trackY;
        private readonly CheckBox _chkGuides;
        private readonly CheckBox _chkAuto250Kb;
        private readonly Label _lblInfo;

        private bool _suppressEvents;

        public MainForm()
        {
            Text = "Finnish Passport Photo Cropper (36x47 mm / 500x653 px)";
            ClientSize = new Size(1060, 740);
            MinimumSize = new Size(860, 580);
            StartPosition = FormStartPosition.CenterScreen;

            _controlPanel = new Panel
            {
                Dock = DockStyle.Right,
                Width = 310,
                BackColor = Color.FromArgb(245, 246, 248),
                Padding = new Padding(12)
            };

            _canvasPanel = new DoubleBufferedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(38, 42, 48)
            };

            _canvasPanel.Paint += CanvasPanel_Paint;
            _canvasPanel.MouseDown += CanvasPanel_MouseDown;
            _canvasPanel.MouseMove += CanvasPanel_MouseMove;
            _canvasPanel.MouseUp += CanvasPanel_MouseUp;
            _canvasPanel.MouseWheel += CanvasPanel_MouseWheel;
            _canvasPanel.Resize += (s, e) => { FitView(); _canvasPanel.Invalidate(); };

            int y = 14;
            _btnOpen = new Button { Text = "Open JPEG...", Location = new Point(14, y), Size = new Size(134, 32) };
            _btnOpen.Click += BtnOpen_Click;

            _btnCenter = new Button { Text = "Center Frame", Location = new Point(156, y), Size = new Size(134, 32), Enabled = false };
            _btnCenter.Click += (s, e) => { CenterCrop(); SyncSliders(); _canvasPanel.Invalidate(); };
            y += 38;

            _btnRotLeft = new Button { Text = "-90°", Location = new Point(14, y), Size = new Size(88, 30), Enabled = false };
            _btnRotLeft.Click += (s, e) => RotateSource(RotateFlipType.Rotate270FlipNone);

            _btnRotRight = new Button { Text = "+90°", Location = new Point(108, y), Size = new Size(88, 30), Enabled = false };
            _btnRotRight.Click += (s, e) => RotateSource(RotateFlipType.Rotate90FlipNone);

            _btnRot180 = new Button { Text = "180°", Location = new Point(202, y), Size = new Size(88, 30), Enabled = false };
            _btnRot180.Click += (s, e) => RotateSource(RotateFlipType.Rotate180FlipNone);
            y += 38;

            Label lblScale = new Label { Text = "Crop Size (relative to image):", Location = new Point(14, y), AutoSize = true };
            y += 20;
            _trackScale = new TrackBar { Location = new Point(10, y), Size = new Size(284, 45), Minimum = 15, Maximum = 100, Value = 60, TickFrequency = 10, Enabled = false };
            _trackScale.ValueChanged += TrackScale_ValueChanged;
            y += 48;

            Label lblX = new Label { Text = "Horizontal Position (X):", Location = new Point(14, y), AutoSize = true };
            y += 20;
            _trackX = new TrackBar { Location = new Point(10, y), Size = new Size(284, 45), Minimum = 0, Maximum = 1000, Value = 500, TickFrequency = 100, Enabled = false };
            _trackX.ValueChanged += TrackPosition_ValueChanged;
            y += 48;

            Label lblY = new Label { Text = "Vertical Position (Y):", Location = new Point(14, y), AutoSize = true };
            y += 20;
            _trackY = new TrackBar { Location = new Point(10, y), Size = new Size(284, 45), Minimum = 0, Maximum = 1000, Value = 500, TickFrequency = 100, Enabled = false };
            _trackY.ValueChanged += TrackPosition_ValueChanged;
            y += 50;

            _chkGuides = new CheckBox { Text = "Show Crown / Chin / Center Guides", Location = new Point(14, y), Size = new Size(276, 22), Checked = true };
            _chkGuides.CheckedChanged += (s, e) => _canvasPanel.Invalidate();
            y += 26;

            _chkAuto250Kb = new CheckBox { Text = "Keep digital JPEG <= 250 KB", Location = new Point(14, y), Size = new Size(276, 22), Checked = true };
            y += 34;

            _btnSaveDigital = new Button
            {
                Text = "Export Digital (500x653 JPEG)",
                Location = new Point(14, y),
                Size = new Size(276, 36),
                BackColor = Color.FromArgb(0, 92, 175),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Enabled = false
            };
            _btnSaveDigital.FlatAppearance.BorderSize = 0;
            _btnSaveDigital.Click += BtnSaveDigital_Click;
            y += 46;

            _lblInfo = new Label
            {
                Location = new Point(14, y),
                Size = new Size(276, 230),
                Font = new Font("Consolas", 8.5f),
                Text = "Open a JPEG photo to begin.\n\n" +
                       "Guides (36x47 mm / 500x653 px):\n" +
                       "- Crown to chin: 32-36 mm\n" +
                       "  (445-500 px)\n" +
                       "- Top space: 4-6 mm (56-84 px)\n" +
                       "- Bottom space: 7-9 mm\n" +
                       "  (96-124 px)\n" +
                       "- Exclude hair & beard from\n" +
                       "  crown-to-chin measurement."
            };

            _controlPanel.Controls.AddRange(new Control[]
            {
                _btnOpen, _btnCenter,
                _btnRotLeft, _btnRotRight, _btnRot180,
                lblScale, _trackScale,
                lblX, _trackX,
                lblY, _trackY,
                _chkGuides, _chkAuto250Kb,
                _btnSaveDigital, _lblInfo
            });

            Controls.Add(_canvasPanel);
            Controls.Add(_controlPanel);
        }

        private void RotateSource(RotateFlipType flipType)
        {
            if (_sourceImage == null) return;
            _sourceImage.RotateFlip(flipType);
            FitView();
            SetCropHeightByRatio(0.65f);
            CenterCrop();
            SyncSliders();
            _canvasPanel.Invalidate();
        }

        private void BtnOpen_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "JPEG Images (*.jpg;*.jpeg)|*.jpg;*.jpeg";
                ofd.Title = "Select a Passport Photo (JPEG)";
                if (ofd.ShowDialog() != DialogResult.OK) return;

                try
                {
                    using (var fs = new FileStream(ofd.FileName, FileMode.Open, FileAccess.Read))
                    using (var temp = Image.FromStream(fs))
                    {
                        if (_sourceImage != null) _sourceImage.Dispose();
                        _sourceImage = new Bitmap(temp);
                    }

                    _trackScale.Enabled = true;
                    _trackX.Enabled = true;
                    _trackY.Enabled = true;
                    _btnCenter.Enabled = true;
                    _btnRotLeft.Enabled = true;
                    _btnRotRight.Enabled = true;
                    _btnRot180.Enabled = true;
                    _btnSaveDigital.Enabled = true;

                    FitView();
                    SetCropHeightByRatio(0.65f);
                    CenterCrop();
                    SyncSliders();
                    _canvasPanel.Invalidate();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to load image: " + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void FitView()
        {
            if (_sourceImage == null || _canvasPanel.Width <= 0 || _canvasPanel.Height <= 0) return;
            const float pad = 24f;
            float availW = Math.Max(50f, _canvasPanel.Width - pad * 2);
            float availH = Math.Max(50f, _canvasPanel.Height - pad * 2);
            _viewScale = Math.Min(availW / _sourceImage.Width, availH / _sourceImage.Height);
            float drawW = _sourceImage.Width * _viewScale;
            float drawH = _sourceImage.Height * _viewScale;
            _viewOffset = new PointF((_canvasPanel.Width - drawW) / 2f, (_canvasPanel.Height - drawH) / 2f);
        }

        private void SetCropHeightByRatio(float heightRatioOfImage)
        {
            if (_sourceImage == null) return;
            float minH = Math.Min(120f, _sourceImage.Height * 0.15f);
            float maxH = Math.Min(_sourceImage.Height, (float)(_sourceImage.Width / AspectRatio));
            float h = Math.Max(minH, Math.Min(maxH, _sourceImage.Height * heightRatioOfImage));
            float w = (float)(h * AspectRatio);
            float cx = _cropRect.Width > 0 ? _cropRect.X + _cropRect.Width / 2f : _sourceImage.Width / 2f;
            float cy = _cropRect.Height > 0 ? _cropRect.Y + _cropRect.Height / 2f : _sourceImage.Height / 2f;
            _cropRect = new RectangleF(cx - w / 2f, cy - h / 2f, w, h);
            ClampCropToImage();
        }

        private void CenterCrop()
        {
            if (_sourceImage == null) return;
            _cropRect.X = (_sourceImage.Width - _cropRect.Width) / 2f;
            _cropRect.Y = (_sourceImage.Height - _cropRect.Height) / 2f;
            ClampCropToImage();
        }

        private void ClampCropToImage()
        {
            if (_sourceImage == null) return;
            if (_cropRect.Width > _sourceImage.Width)
            {
                _cropRect.Width = _sourceImage.Width;
                _cropRect.Height = (float)(_cropRect.Width / AspectRatio);
            }
            if (_cropRect.Height > _sourceImage.Height)
            {
                _cropRect.Height = _sourceImage.Height;
                _cropRect.Width = (float)(_cropRect.Height * AspectRatio);
            }
            if (_cropRect.X < 0) _cropRect.X = 0;
            if (_cropRect.Y < 0) _cropRect.Y = 0;
            if (_cropRect.Right > _sourceImage.Width) _cropRect.X = _sourceImage.Width - _cropRect.Width;
            if (_cropRect.Bottom > _sourceImage.Height) _cropRect.Y = _sourceImage.Height - _cropRect.Height;
        }

        private void SyncSliders()
        {
            if (_sourceImage == null) return;
            _suppressEvents = true;
            try
            {
                float maxH = Math.Min(_sourceImage.Height, (float)(_sourceImage.Width / AspectRatio));
                int scaleVal = (int)Math.Round(Math.Max(_trackScale.Minimum, Math.Min(_trackScale.Maximum, (_cropRect.Height / maxH) * 100f)));
                _trackScale.Value = scaleVal;

                float availX = _sourceImage.Width - _cropRect.Width;
                _trackX.Value = availX > 0.5f ? (int)Math.Round((_cropRect.X / availX) * 1000f) : 500;

                float availY = _sourceImage.Height - _cropRect.Height;
                _trackY.Value = availY > 0.5f ? (int)Math.Round((_cropRect.Y / availY) * 1000f) : 500;
            }
            finally
            {
                _suppressEvents = false;
            }
            UpdateInfoLabel();
        }

        private void TrackScale_ValueChanged(object sender, EventArgs e)
        {
            if (_suppressEvents || _sourceImage == null) return;
            float maxH = Math.Min(_sourceImage.Height, (float)(_sourceImage.Width / AspectRatio));
            float targetH = Math.Max(80f, maxH * (_trackScale.Value / 100f));
            float targetW = (float)(targetH * AspectRatio);
            float cx = _cropRect.X + _cropRect.Width / 2f;
            float cy = _cropRect.Y + _cropRect.Height / 2f;
            _cropRect = new RectangleF(cx - targetW / 2f, cy - targetH / 2f, targetW, targetH);
            ClampCropToImage();
            SyncSliders();
            _canvasPanel.Invalidate();
        }

        private void TrackPosition_ValueChanged(object sender, EventArgs e)
        {
            if (_suppressEvents || _sourceImage == null) return;
            float availX = Math.Max(0f, _sourceImage.Width - _cropRect.Width);
            float availY = Math.Max(0f, _sourceImage.Height - _cropRect.Height);
            _cropRect.X = availX * (_trackX.Value / 1000f);
            _cropRect.Y = availY * (_trackY.Value / 1000f);
            UpdateInfoLabel();
            _canvasPanel.Invalidate();
        }

        private PointF ScreenToImage(Point screenPt)
        {
            return new PointF(
                (screenPt.X - _viewOffset.X) / _viewScale,
                (screenPt.Y - _viewOffset.Y) / _viewScale
            );
        }

        private RectangleF GetCropScreenRect()
        {
            return new RectangleF(
                _viewOffset.X + _cropRect.X * _viewScale,
                _viewOffset.Y + _cropRect.Y * _viewScale,
                _cropRect.Width * _viewScale,
                _cropRect.Height * _viewScale
            );
        }

        private void CanvasPanel_MouseDown(object sender, MouseEventArgs e)
        {
            if (_sourceImage == null || e.Button != MouseButtons.Left) return;
            RectangleF sr = GetCropScreenRect();
            RectangleF brHandle = new RectangleF(sr.Right - 14f, sr.Bottom - 14f, 20f, 20f);
            _lastMouseImgPt = ScreenToImage(e.Location);

            if (brHandle.Contains(e.Location))
            {
                _isDraggingResize = true;
            }
            else if (sr.Contains(e.Location))
            {
                _isDraggingMove = true;
            }
        }

        private void CanvasPanel_MouseMove(object sender, MouseEventArgs e)
        {
            if (_sourceImage == null) return;
            RectangleF sr = GetCropScreenRect();
            RectangleF brHandle = new RectangleF(sr.Right - 14f, sr.Bottom - 14f, 20f, 20f);

            if (!_isDraggingMove && !_isDraggingResize)
            {
                if (brHandle.Contains(e.Location)) _canvasPanel.Cursor = Cursors.SizeNWSE;
                else if (sr.Contains(e.Location)) _canvasPanel.Cursor = Cursors.SizeAll;
                else _canvasPanel.Cursor = Cursors.Default;
                return;
            }

            PointF curImgPt = ScreenToImage(e.Location);
            float dx = curImgPt.X - _lastMouseImgPt.X;
            float dy = curImgPt.Y - _lastMouseImgPt.Y;
            _lastMouseImgPt = curImgPt;

            if (_isDraggingMove)
            {
                _cropRect.X += dx;
                _cropRect.Y += dy;
                ClampCropToImage();
            }
            else if (_isDraggingResize)
            {
                float newH = Math.Max(80f, _cropRect.Height + dy);
                float maxH = Math.Min(_sourceImage.Height - _cropRect.Y, (float)((_sourceImage.Width - _cropRect.X) / AspectRatio));
                newH = Math.Min(newH, maxH);
                _cropRect.Height = newH;
                _cropRect.Width = (float)(newH * AspectRatio);
                ClampCropToImage();
            }

            SyncSliders();
            _canvasPanel.Invalidate();
        }

        private void CanvasPanel_MouseUp(object sender, MouseEventArgs e)
        {
            _isDraggingMove = false;
            _isDraggingResize = false;
        }

        private void CanvasPanel_MouseWheel(object sender, MouseEventArgs e)
        {
            if (_sourceImage == null) return;
            float delta = e.Delta > 0 ? 0.04f : -0.04f;
            float maxH = Math.Min(_sourceImage.Height, (float)(_sourceImage.Width / AspectRatio));
            float currentRatio = _cropRect.Height / maxH;
            SetCropHeightByRatio(Math.Max(0.15f, Math.Min(1.0f, currentRatio - delta)));
            SyncSliders();
            _canvasPanel.Invalidate();
        }

        private void CanvasPanel_Paint(object sender, PaintEventArgs e)
        {
            if (_sourceImage == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            RectangleF imgDest = new RectangleF(_viewOffset.X, _viewOffset.Y, _sourceImage.Width * _viewScale, _sourceImage.Height * _viewScale);
            g.DrawImage(_sourceImage, imgDest);

            RectangleF cr = GetCropScreenRect();

            // Dim area outside crop box
            using (Region dimRegion = new Region(imgDest))
            {
                dimRegion.Exclude(cr);
                using (SolidBrush dimBrush = new SolidBrush(Color.FromArgb(145, 0, 0, 0)))
                {
                    g.FillRegion(dimBrush, dimRegion);
                }
            }

            // Crop border
            using (Pen borderPen = new Pen(Color.FromArgb(80, 190, 255), 2f))
            {
                g.DrawRectangle(borderPen, cr.X, cr.Y, cr.Width, cr.Height);
            }

            // Bottom-right resize handle
            g.FillRectangle(Brushes.DeepSkyBlue, cr.Right - 6f, cr.Bottom - 6f, 12f, 12f);
            g.DrawRectangle(Pens.White, cr.Right - 6f, cr.Bottom - 6f, 12f, 12f);

            if (_chkGuides.Checked)
            {
                // Finnish passport proportions on 47 mm height:
                // Top margin: 4-6 mm -> 4/47 to 6/47 from top
                // Crown-to-chin: 32-36 mm -> head height is 32/47 to 36/47 of frame height
                // Bottom margin: 7-9 mm -> 7/47 to 9/47 from bottom
                float topMinY = cr.Y + cr.Height * (4f / 47f);
                float topMaxY = cr.Y + cr.Height * (6f / 47f);
                float botMaxY = cr.Bottom - cr.Height * (7f / 47f);
                float botMinY = cr.Bottom - cr.Height * (9f / 47f);
                float centerX = cr.X + cr.Width / 2f;

                using (Pen centerPen = new Pen(Color.FromArgb(200, 255, 230, 80), 1.2f) { DashStyle = DashStyle.Dash })
                {
                    g.DrawLine(centerPen, centerX, cr.Y, centerX, cr.Bottom);
                }

                using (Brush bandBrush = new SolidBrush(Color.FromArgb(55, 40, 220, 120)))
                {
                    // Ideal crown band (4-6 mm from top)
                    g.FillRectangle(bandBrush, cr.X, topMinY, cr.Width, topMaxY - topMinY);
                    // Ideal chin band (7-9 mm from bottom)
                    g.FillRectangle(bandBrush, cr.X, botMinY, cr.Width, botMaxY - botMinY);
                }

                using (Pen guidePen = new Pen(Color.FromArgb(210, 60, 235, 140), 1f) { DashStyle = DashStyle.Dot })
                {
                    g.DrawLine(guidePen, cr.X, topMinY, cr.Right, topMinY);
                    g.DrawLine(guidePen, cr.X, topMaxY, cr.Right, topMaxY);
                    g.DrawLine(guidePen, cr.X, botMinY, cr.Right, botMinY);
                    g.DrawLine(guidePen, cr.X, botMaxY, cr.Right, botMaxY);
                }

                using (Font tagFont = new Font("Segoe UI", 8f, FontStyle.Bold))
                using (Brush tagBrush = new SolidBrush(Color.FromArgb(230, 140, 255, 185)))
                {
                    g.DrawString("Crown (4-6mm)", tagFont, tagBrush, cr.X + 4, Math.Max(cr.Y + 1, topMinY - 14));
                    g.DrawString("Chin (7-9mm)", tagFont, tagBrush, cr.X + 4, Math.Min(cr.Bottom - 14, botMaxY + 2));
                }
            }
        }

        private void UpdateInfoLabel()
        {
            if (_sourceImage == null) return;
            int cw = (int)Math.Round(_cropRect.Width);
            int ch = (int)Math.Round(_cropRect.Height);
            string resWarning = (cw < DigitalWidth || ch < DigitalHeight)
                ? "WARNING: Crop smaller than 500x653 px (upscaling reduces sharpness)."
                : "Resolution OK for 500x653 px digital export.";

            // If crown is placed at ~5 mm (5/47) and chin at ~8 mm (8/47), head span is ~34/47 (~34 mm)
            float estHeadPx = ch * (34f / 47f);
            float estHeadMm = estHeadPx * (47f / ch);

            _lblInfo.Text = string.Format(
                "Source: {0} x {1} px\n" +
                "Crop:   {2} x {3} px\n" +
                "Pos:    ({4}, {5})\n" +
                "Est. head (if aligned): ~{6:0.0} mm\n\n" +
                "{7}",
                _sourceImage.Width, _sourceImage.Height,
                cw, ch,
                (int)Math.Round(_cropRect.X), (int)Math.Round(_cropRect.Y),
                estHeadMm,
                resWarning
            );
        }

        private void BtnSaveDigital_Click(object sender, EventArgs e)
        {
            if (_sourceImage == null) return;

            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "JPEG Image (*.jpg)|*.jpg";
                sfd.FileName = "finland_passport_500x653.jpg";
                sfd.Title = "Save Finnish Digital Passport Photo (500x653)";
                if (sfd.ShowDialog() != DialogResult.OK) return;

                try
                {
                    using (Bitmap outBmp = new Bitmap(DigitalWidth, DigitalHeight, PixelFormat.Format24bppRgb))
                    {
                        outBmp.SetResolution(96f, 96f);
                        using (Graphics g = Graphics.FromImage(outBmp))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.CompositingQuality = CompositingQuality.HighQuality;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.HighQuality;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                            RectangleF src = _cropRect;
                            Rectangle dst = new Rectangle(0, 0, DigitalWidth, DigitalHeight);
                            g.DrawImage(_sourceImage, dst, src, GraphicsUnit.Pixel);
                        }

                        byte[] jpegBytes = EncodeJpeg(outBmp, _chkAuto250Kb.Checked ? 92L : 95L);
                        if (_chkAuto250Kb.Checked && jpegBytes.Length > MaxDigitalBytes)
                        {
                            for (long q = 88L; q >= 50L; q -= 4L)
                            {
                                jpegBytes = EncodeJpeg(outBmp, q);
                                if (jpegBytes.Length <= MaxDigitalBytes) break;
                            }
                        }

                        File.WriteAllBytes(sfd.FileName, jpegBytes);
                        MessageBox.Show(
                            string.Format("Saved {0} ({1} KB, {2}x{3} px).",
                                Path.GetFileName(sfd.FileName),
                                (jpegBytes.Length / 1024.0).ToString("0.0"),
                                DigitalWidth, DigitalHeight),
                            "Export Complete",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to save JPEG: " + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static byte[] EncodeJpeg(Bitmap bmp, long quality)
        {
            ImageCodecInfo jpgCodec = GetJpegCodec();
            using (EncoderParameters encParams = new EncoderParameters(1))
            {
                encParams.Param[0] = new EncoderParameter(Encoder.Quality, quality);
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, jpgCodec, encParams);
                    return ms.ToArray();
                }
            }
        }

        private static ImageCodecInfo GetJpegCodec()
        {
            foreach (ImageCodecInfo codec in ImageCodecInfo.GetImageEncoders())
            {
                if (codec.MimeType.Equals("image/jpeg", StringComparison.OrdinalIgnoreCase))
                    return codec;
            }
            throw new InvalidOperationException("JPEG encoder not found.");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _sourceImage != null)
            {
                _sourceImage.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }

        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}