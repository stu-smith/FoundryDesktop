using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WhiteLightRising.Foundry;

/// <summary>
/// Shows <see cref="SunriseScene"/>, drawn on a thread of its own so that the progress bar keeps moving
/// however long a frame takes. Shows only its last moment if Windows' animations are turned off.
/// </summary>
internal sealed class SunriseView : Image
{
    private const double Settled = 3.1;

    /// <summary>The most dots drawn for each unit of size. Beyond this it costs more than it shows.</summary>
    private const double SharpestScale = 1.5;

    private static readonly TimeSpan _frame = TimeSpan.FromSeconds(1 / 30.0);

    /// <summary>A frame that takes this long is too slow, as on an old PC or in a debug build, so fewer dots are drawn.</summary>
    private static readonly TimeSpan _tooSlow = TimeSpan.FromMilliseconds(28);

    private readonly Stopwatch _clock;
    private readonly CancellationTokenSource _stop = new();

    /// <param name="clock">The time the sunrise runs on. It can be started later, and shows night until it is.</param>
    public SunriseView(double width, double height, Stopwatch clock)
    {
        _clock = clock;
        Width = width;
        Height = height;
        Stretch = Stretch.Fill;
    }

    /// <summary>Call once, when the window has a screen to be on.</summary>
    public void Start()
    {
        double scale = Math.Min(VisualTreeHelper.GetDpi(this).PixelsPerDip, SharpestScale);
        bool moving = SystemParameters.ClientAreaAnimation;
        (double width, double height) = (Width, Height);
        new Thread(() => Run(width, height, scale, moving)) { Name = "Splash sunrise", IsBackground = true }.Start();
    }

    public void Stop() => _stop.Cancel();

    private void Run(double width, double height, double scale, bool moving)
    {
        try
        {
            Canvas canvas = new(width, height, scale);
            if (!moving)
            {
                Show(canvas, Settled);
                return;
            }

            for (int count = 0; !_stop.IsCancellationRequested; count++)
            {
                long started = Stopwatch.GetTimestamp();
                Show(canvas, _clock.Elapsed.TotalSeconds);
                TimeSpan took = Stopwatch.GetElapsedTime(started);

                // Judged while it is still night, when the change cannot be seen. The first frames include compiling.
                if (count == 2 && took > _tooSlow) canvas = new Canvas(width, height, scale * 0.6);
                if (took < _frame) _stop.Token.WaitHandle.WaitOne(_frame - took);
            }
        }
        catch (OperationCanceledException)
        {
            // The splash screen has gone.
        }
        catch (Exception exception)
        {
            // Only decoration: without it the splash screen is dark, and the app still opens.
            Trace.TraceError($"The splash screen's sunrise failed: {exception}");
        }
    }

    private void Show(Canvas canvas, double seconds)
    {
        canvas.Scene.Draw(canvas.Pixels, seconds, SunriseScene.Rise(seconds));
        Dispatcher.Invoke(() =>
        {
            canvas.Bitmap ??= new WriteableBitmap(canvas.Width, canvas.Height, 96, 96, PixelFormats.Bgr32, null);
            canvas.Bitmap.WritePixels(new Int32Rect(0, 0, canvas.Width, canvas.Height), canvas.Pixels, canvas.Width * 4, 0);
            Source = canvas.Bitmap;
        }, System.Windows.Threading.DispatcherPriority.Render, _stop.Token);
    }

    private sealed class Canvas(double width, double height, double scale)
    {
        public int Width { get; } = (int)Math.Round(width * scale);
        public int Height { get; } = (int)Math.Round(height * scale);
        public SunriseScene Scene { get; } = new((int)Math.Round(width * scale), (int)Math.Round(height * scale));
        public int[] Pixels { get; } = new int[(int)Math.Round(width * scale) * (int)Math.Round(height * scale)];
        public WriteableBitmap? Bitmap { get; set; } // Made on the window's thread.
    }
}
