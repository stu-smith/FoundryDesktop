using WhiteLightRising.Foundry;

namespace Foundry.Desktop.Tests;

public class SunriseTests
{
    [Fact]
    public void The_sun_rises_and_never_stops()
    {
        float before = -1;
        for (double seconds = 0; seconds < 20; seconds += 0.1)
        {
            float rise = SunriseScene.Rise(seconds);
            Assert.True(rise >= before && rise <= 1.15f, $"{rise} at {seconds}");
            before = rise;
        }

        Assert.Equal(0, SunriseScene.Rise(0));
        Assert.InRange(SunriseScene.Rise(3.1), 0.99f, 1.01f);

        const int Width = 200, Height = 110;
        SunriseScene scene = new(Width, Height);
        int[] pixels = new int[Width * Height];
        double Light(int x, int y) => System.Drawing.Color.FromArgb(pixels[y * Width + x]).GetBrightness();

        scene.Draw(pixels, 0, 0);
        Assert.All(pixels, pixel => Assert.True(System.Drawing.Color.FromArgb(pixel) is { A: 255, R: < 20, G: < 20, B: < 20 }));
        scene.Draw(pixels, 3.1, 1);
        Assert.True(Light(140, 60) > 0.9, "The sun is up, seven tenths of the way across.");
        Assert.InRange(Light(10, 5), 0.05, 0.4);
    }
}
