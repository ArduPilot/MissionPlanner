using System;

namespace MissionPlanner.Utilities
{
    /// <summary>
    /// Plain 32bpp pixel buffer for a generated spectrogram, so generating one needs no imaging library.
    /// Pixels are 0xAARRGGBB, stored row by row from the top left, and start out transparent.
    /// </summary>
    public class SpectrogramImage
    {
        public SpectrogramImage(int width, int height)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));

            Width = width;
            Height = height;
            Pixels = new int[checked(width * height)];
        }

        public int Width { get; }

        public int Height { get; }

        public int[] Pixels { get; }

        public int this[int x, int y]
        {
            get { return Pixels[Offset(x, y)]; }
            set { Pixels[Offset(x, y)] = value; }
        }

        private int Offset(int x, int y)
        {
            // without this an x past the end would silently land on the next row
            if (x < 0 || x >= Width) throw new ArgumentOutOfRangeException(nameof(x));
            if (y < 0 || y >= Height) throw new ArgumentOutOfRangeException(nameof(y));

            return y * Width + x;
        }
    }
}
