using System.Drawing.Imaging;

namespace WarGB
{
	public partial class LCDControl : UserControl
	{
		public bool UseOriginalGreen = true;
		public bool WithGhosting = false;
		public bool AccurateColors = false;

		public float LCDScale = 1.0f;

		// For fast rendering.
		private readonly Bitmap _bitmap;
		private readonly int[] _pixelBuffer = new int[PPU.kWidth * PPU.kHeight];

		// The four shades of green we'll use for the Game Boy's LCD.
		private static readonly Color[] _originalGreenColors =
		[
			Color.GreenYellow,
			Color.LimeGreen,
			Color.Green,
			Color.DarkGreen
		];
		// The four shades we'll use for a black and white Game Boy.
		private static readonly Color[] _blackAndWhiteColors =
		[
			Color.White,
			Color.LightGray,
			Color.Gray,
			Color.Black
		];

		// Used for ghosting.
		private readonly int[,] _lastBrushIndex = new int[PPU.kWidth, PPU.kHeight];

		public LCDControl()
		{
			InitializeComponent();

			_bitmap = new Bitmap(PPU.kWidth, PPU.kHeight, PixelFormat.Format32bppPArgb);

			Array.Clear(_lastBrushIndex);
		}

		public void Render()
		{
			LCDScale = (float)Size.Width / PPU.kWidth;

			int clearColorValue;

			// SGB screen masks 2 and 3 are just solid colors.
			if (PPU.Instance.ScreenMask == 2)
			{
				clearColorValue = Color.Black.ToArgb();
				Array.Fill(_pixelBuffer, clearColorValue);
				RenderPixelBuffer();
				return;
			}
			else if (PPU.Instance.ScreenMask == 3)
			{
				clearColorValue = Color.White.ToArgb();
				Array.Fill(_pixelBuffer, clearColorValue);
				RenderPixelBuffer();
				return;
			}

			// Clear the screen with the appropriate color.
			Color clearColor = UseOriginalGreen ? _originalGreenColors[0] : _blackAndWhiteColors[0];
			if (SGB.Instance.Enabled)
			{
				clearColor = SGB.Instance.ClearColor;
			}
			clearColorValue = clearColor.ToArgb();
			Array.Fill(_pixelBuffer, clearColorValue);

			// Read from the PPU's front buffer and render to our pixel buffer.
			for (int x = 0; x < PPU.kWidth; ++x)
			{
				for (int y = 0; y < PPU.kHeight; ++y)
				{
					Color pixelColor;
					int brushIndex = PPU.Instance.LCDFrontBuffer[x, y].Color;

					if (SGB.Instance.Enabled)
					{
						pixelColor = PPU.Instance.LCDFrontBuffer[x, y].Palette.Colors[brushIndex];
					}
					else if (CPU.Instance.PlayingCGBGame)
					{
						pixelColor = PPU.Instance.LCDFrontBuffer[x, y].Palette.Colors[brushIndex];

						// If we want accurate colors, wash the color out some.
						if (AccurateColors)
						{
							// TODO: Improve this algorithm?
							int newR = Math.Min((int)(pixelColor.R * 1.42f), 255);
							int newG = Math.Min((int)(pixelColor.G * 1.42f), 255);
							int newB = Math.Min((int)(pixelColor.B * 1.42f), 255);
							pixelColor = Color.FromArgb(pixelColor.A, newR, newG, newB);
						}
					}
					else
					{
						// When original green ghosting is enabled, "ramp" down the color.
						if (WithGhosting)
						{
							if (brushIndex < _lastBrushIndex[x, y])
							{
								brushIndex = _lastBrushIndex[x, y] - 1;
							}
							_lastBrushIndex[x, y] = brushIndex;
						}

						// No need to render this pixel again.
						if (brushIndex == 0)
						{
							continue;
						}

						pixelColor = UseOriginalGreen ? _originalGreenColors[brushIndex] : _blackAndWhiteColors[brushIndex];
					}

					// Render the pixel to the pixel buffer.
					int colorValue = pixelColor.ToArgb();
					_pixelBuffer[x + y * PPU.kWidth] = colorValue;
				}
			}

			RenderPixelBuffer();
		}

		// Copy the pixel buffer to the bitmap and trigger a repaint call.
		private void RenderPixelBuffer()
		{
			// If we've been disposed, ignore.
			if (IsDisposed)
			{
				return;
			}

			BitmapData data = _bitmap.LockBits(new Rectangle(0, 0, _bitmap.Width, _bitmap.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
			System.Runtime.InteropServices.Marshal.Copy(_pixelBuffer, 0, data.Scan0, _pixelBuffer.Length);
			_bitmap.UnlockBits(data);
			Invalidate();
		}

		// Paint the bitmap to the Graphics object.
		private void LCDControl_Paint(object sender, PaintEventArgs e)
		{
			// If we've been disposed, ignore.
			if (IsDisposed)
			{
				return;
			}

			e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
			e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
			e.Graphics.DrawImage(_bitmap, 0, 0, PPU.kWidth * LCDScale, PPU.kHeight * LCDScale);
		}
	}
}
