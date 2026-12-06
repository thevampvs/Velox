using System;
using System.Runtime.InteropServices;

namespace VK_UI3.Helpers
{
    public static class DisplayHelper
    {
        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        private const int VREFRESH = 116;

        private static int _cachedRefreshRate = 0;

        /// <summary>
        /// Возвращает частоту обновления текущего экрана в Гц (например, 60, 144, 240, 320).
        /// </summary>
        public static int GetMonitorRefreshRate()
        {
            if (_cachedRefreshRate > 0)
                return _cachedRefreshRate;

            try
            {
                IntPtr hdc = GetDC(IntPtr.Zero);
                if (hdc != IntPtr.Zero)
                {
                    int rate = GetDeviceCaps(hdc, VREFRESH);
                    ReleaseDC(IntPtr.Zero, hdc);
                    if (rate > 0)
                    {
                        _cachedRefreshRate = rate;
                        return rate;
                    }
                }
            }
            catch { }

            _cachedRefreshRate = 60;
            return 60;
        }
    }
}
