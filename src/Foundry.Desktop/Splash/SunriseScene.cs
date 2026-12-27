using System.Runtime.CompilerServices;

namespace WhiteLightRising.Foundry;

/// <summary>
/// The website's sunrise (<c>HorizonCanvas.tsx</c>), over a sea. The sky is not a picture or a gradient:
/// it is sunlight scattered once by air, dust and ozone on its way through a round atmosphere, so the
/// blue overhead, the amber at the line and the Earth's shadow lifting off them are worked out, not
/// chosen. The clouds are lit by what is left of that light where they are, and the sea reflects it all
/// from moving waves.
/// </summary>
/// <remarks>
/// Everything is linear light until the last step of a frame. As on the website, the one thing that is
/// not to scale is the sun, which is drawn far larger than it really looks. Not thread-safe: one frame
/// at a time, though a frame is drawn on several threads.
/// </remarks>
internal sealed class SunriseScene
{
    /// <summary>How far down the picture the horizon is, and how far across the sun: the website's --horizon-y and --sun-x.</summary>
    private const float HorizonAt = 0.6f, SunAt = 0.7f;

    /// <summary>The sky from the horizon to the top of the picture, in radians.</summary>
    private const float SkySpan = 27 * MathF.PI / 180;

    private const float SunRadius = 0.056f; // Of the picture's height.

    // ---- The atmosphere, in kilometres. Coefficients are for red, green and blue at sea level. ----
    private const float Ground = 6360, Top = 6430;
    private const float RayleighHeight = 8, MieHeight = 1.2f, MieScatter = 0.0040f, MieExtinct = 0.0044f, MieG = 0.78f;
    private static readonly float[] _rayleigh = [0.0058f, 0.01356f, 0.0331f];
    private static readonly float[] _ozone = [0.00085f, 0.00245f, 0.00011f];

    // How much sunlight gets through, by height and by the angle of the sun there.
    private const int LutHeights = 48, LutAngles = 256;
    private static readonly Lazy<float[]> _transmittance = new(BuildTransmittance);

    // The sky, worked out coarsely for each frame. Rows crowd towards the horizon, where it changes fastest.
    private const int SkyColumns = 72, SkyRows = 48, SkySteps = 20;
    private const float SkyTop = 1.05f; // Radians; higher than the picture, for the waves to reflect.
    private readonly float[] _sky = new float[SkyColumns * SkyRows * 3];

    private const int WaveSize = 256;
    private static readonly Lazy<(float[] X, float[] Z)> _waves = new(BuildWaves);

    /// <summary>Each layer of waves: the metres its pattern covers, how it moves in metres a second, how steep it is.</summary>
    private static readonly (float Size, float X, float Z, float Steepness)[] _layers =
        [(5.3f, 0.35f, -0.55f, 0.055f), (19, -0.8f, -1.3f, 0.050f), (83, 1.2f, -2.9f, 0.032f)];

    private readonly int _width, _height, _horizon;
    private readonly float _radiansPerPixel, _sunX, _sunRadius;
    private readonly float[] _cloud, _cloudLight; // How thick, and how much of the sun reaches the side we see.
    private readonly (int X, int Y, float Size, float Light, float Rate, float Phase)[] _stars;
    private readonly float[] _noise = new float[4096];
    private readonly ParallelOptions _threads = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) };

    public SunriseScene(int width, int height)
    {
        _width = width;
        _height = height;
        _horizon = (int)MathF.Round(height * HorizonAt);
        _radiansPerPixel = SkySpan / _horizon;
        _sunX = width * SunAt;
        _sunRadius = height * SunRadius;
        _cloud = new float[width * _horizon];
        _cloudLight = new float[width * _horizon];
        Parallel.For(0, _horizon, _threads, BuildClouds);

        Random random = new(1977); // The same sky every time.
        float scale = height / 440f;
        _stars = new (int, int, float, float, float, float)[170];
        for (int i = 0; i < _stars.Length; i++)
        {
            float size = MathF.Pow(random.NextSingle(), 5); // Mostly faint, a few bright.
            _stars[i] = (random.Next(width), (int)(random.NextSingle() * _horizon * 0.93f), (0.45f + 0.45f * size) * scale,
                0.10f + 0.75f * size, 3 + 5 * random.NextSingle(), 6.28f * random.NextSingle());
        }

        for (int i = 0; i < _noise.Length; i++) _noise[i] = (random.NextSingle() + random.NextSingle() - 1) * 1.1f;
    }

    /// <summary>
    /// The sun's progress: 0 is night, and 1 is the sun clear of the sea, about three seconds in. It never
    /// stops, so an app that takes longer to load has a sun that is still climbing.
    /// </summary>
    public static float Rise(double seconds)
    {
        double p = Math.Clamp((seconds - 0.1) / 3.0, 0, 1);
        double eased = p * (1.55 - 0.55 * p * p); // Quick at first and slowing, but still moving at the end.
        return (float)(Math.Min(eased, 1) + 0.12 * (1 - Math.Exp(-Math.Max(0, seconds - 3.1) / 12)));
    }

    /// <summary>Draws one moment into <paramref name="pixels"/>, as opaque BGRA.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void Draw(int[] pixels, double seconds, float rise)
    {
        // The light runs from the end of twilight to just after sunrise. The disc is drawn too large to
        // share its angles, so it has a path of its own, breaking the line as the light says it should.
        float elevation = (-7.5f + 9.3f * rise) * MathF.PI / 180;
        float discY = _horizon + _sunRadius * (2.9f - 3.75f * rise);
        float up = Math.Clamp((_horizon - discY + _sunRadius) / (2 * _sunRadius), 0, 1); // How much of the disc is showing.
        float showing = Smooth(0, 1, up);
        BuildSky(elevation);

        // A camera that opens for the dark and stops down as the light comes.
        float exposure = 15f * MathF.Exp(-1.45f * Smooth(0.25f, 1.05f, rise)) * Smooth(-0.25f, 0.45f, rise);

        Span<float> direct = stackalloc float[3];
        Transmit(0.02f, MathF.Sin(MathF.Max(elevation, 0.004f)), direct);
        float peak = MathF.Max(direct[0], 1e-6f);
        Frame frame = new()
        {
            Pixels = pixels, Seconds = (float)seconds, Exposure = exposure, DiscY = discY, Showing = showing, Elevation = elevation,
            // As on the website: the honest colour is nearly pure red, so it is taken part of the way back to white.
            SunG = 1 + (MathF.Sqrt(direct[1] / peak) - 1) * 0.62f,
            SunB = 1 + (MathF.Sqrt(direct[2] / peak) - 1) * 0.72f,
            NoiseShift = (int)(seconds * 60) * 1597,
        };

        // In bands, so a slow start on one thread does not hold up the rest.
        const int Band = 12;
        Parallel.For(0, (_height + Band - 1) / Band, _threads, band =>
        {
            for (int y = band * Band; y < Math.Min(_height, (band + 1) * Band); y++)
            {
                if (y < _horizon) DrawSkyRow(frame, y);
                else DrawSeaRow(frame, y);
            }
        });
        DrawStars(frame, rise);
    }

    private sealed class Frame
    {
        public required int[] Pixels;
        public float Seconds, Exposure, DiscY, Showing, Elevation, SunG, SunB;
        public int NoiseShift;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void DrawSkyRow(Frame frame, int y)
    {
        float angle = (_horizon - y - 0.5f) * _radiansPerPixel;
        float row = SkyRow(angle);

        // Sunlight where the clouds are, seven kilometres up: they catch it before the sea does.
        Span<float> cloudSun = stackalloc float[3];
        Transmit(7, MathF.Sin(frame.Elevation + 0.012f), cloudSun);
        Span<float> haze = stackalloc float[3];
        Transmit(0.02f, MathF.Sin(angle + 0.02f), haze);
        float flatten = 1 - 0.10f * (1 - Smooth(0, 3, (_horizon - frame.DiscY) / _sunRadius)); // Refraction squashes a low sun.
        float dy = (y + 0.5f - frame.DiscY) / flatten;
        float foot = Smooth(1.6f, 0, (_horizon - y) / _sunRadius); // Its foot is seen through more air than its crown.
        float edge = 1.3f / _sunRadius + 0.035f;

        for (int x = 0; x < _width; x++)
        {
            float dx = x + 0.5f - _sunX;
            Sky(MathF.Abs(dx) * _radiansPerPixel, row, out float r, out float g, out float b);

            float thick = _cloud[y * _width + x];
            float far2 = (dx * dx + dy * dy) / (_sunRadius * _sunRadius);
            if (thick > 0.003f)
            {
                // Cloud throws light forwards, so it blazes near the sun and is only tinted away from it.
                float lit = _cloudLight[y * _width + x] * (0.10f + 1.1f / (1 + 0.05f * far2));
                float keep = 1 - 0.8f * thick;
                r = r * keep + thick * (lit * cloudSun[0] * haze[0] + 0.10f * r);
                g = g * keep + thick * (lit * cloudSun[1] * haze[1] + 0.10f * g);
                b = b * keep + thick * (lit * cloudSun[2] * haze[2] + 0.12f * b);
            }

            if (far2 < 1.2f)
            {
                float far = MathF.Sqrt(far2);
                float limb = 1 - 0.6f * (1 - MathF.Sqrt(MathF.Max(0, 1 - far2)));
                float disc = 7.5f * limb * limb * (1 - Smooth(1 - edge, 1 + edge, far)) * (1 - 0.45f * thick);
                r += disc;
                g += disc * frame.SunG * (0.93f - 0.42f * foot) * (0.55f + 0.45f * limb);
                b += disc * frame.SunB * (0.80f - 0.66f * foot) * (0.25f + 0.75f * limb);
            }

            Glare(frame, far2, ref r, ref g, ref b);
            Write(frame, x, y, r, g, b);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void DrawSeaRow(Frame frame, int y)
    {
        const float Eye = 3.2f; // Metres above the water.
        (float[] waveX, float[] waveZ) = _waves.Value;
        float down = (y - _horizon + 0.5f) * _radiansPerPixel;
        float sinDown = MathF.Sin(down), cosDown = MathF.Cos(down);
        float distance = Eye / MathF.Tan(down);
        float pixelDeep = distance * distance / Eye * _radiansPerPixel, pixelWide = distance * _radiansPerPixel;

        // Waves too small to see at this distance still spread the light, so what they lose goes into the blur.
        Span<float> steep = stackalloc float[3];
        float blur2 = 0.00012f;
        for (int i = 0; i < 3; i++)
        {
            float seen = 1 - Smooth(0.02f, 0.22f, MathF.Max(pixelDeep * 0.6f, pixelWide) / _layers[i].Size);
            steep[i] = _layers[i].Steepness * seen;
            blur2 += _layers[i].Steepness * _layers[i].Steepness * (1 - seen * seen);
        }

        float blur = MathF.Sqrt(blur2);
        float discRadius = _sunRadius * _radiansPerPixel;
        float sunUp = MathF.Max((_horizon - frame.DiscY) * _radiansPerPixel, discRadius * 0.35f);
        float spreadUp2 = 4 * blur2 + discRadius * discRadius * 0.3f;
        float spreadAcross2 = 4 * blur2 * (sinDown + 0.12f) * (sinDown + 0.12f) + discRadius * discRadius * 0.3f;
        float glint = 4.2f * discRadius * discRadius / MathF.Sqrt(spreadUp2 * spreadAcross2) * frame.Showing;
        float split = 0.15f * down; // White light parting into its colours as it nears us.
        float dyGlare = y + 0.5f - frame.DiscY;

        for (int x = 0; x < _width; x++)
        {
            float dx = x + 0.5f - _sunX;
            float across = dx * _radiansPerPixel;
            float worldX = distance * across;
            float slopeX = 0, slopeZ = 0;
            for (int i = 0; i < 3; i++)
            {
                if (steep[i] < 0.0005f) continue;
                (float size, float moveX, float moveZ, _) = _layers[i];
                float u = (worldX + moveX * frame.Seconds) / size, v = (distance - moveZ * frame.Seconds) / size;
                Wave(waveX, waveZ, u, v, out float sx, out float sz);
                slopeX += sx * steep[i];
                slopeZ += sz * steep[i];
            }

            // Reflect the line of sight off the slope of the water there.
            float facing = MathF.Max(sinDown + slopeZ * cosDown + slopeX * across, 0.004f);
            float reflectedUp = MathF.Abs(2 * facing - sinDown) + 0.8f * blur;
            float reflectedAcross = across - 2 * facing * slopeX;
            float miss = 1 - MathF.Min(facing + 0.6f * blur, 1);
            float fresnel = 0.02f + 0.98f * miss * miss * miss * miss * miss;

            Sky(MathF.Abs(reflectedAcross), SkyRow(reflectedUp), out float r, out float g, out float b);
            r = r * fresnel + 0.0010f * frame.Showing;
            g = g * fresnel + 0.0016f * frame.Showing;
            b = b * fresnel + 0.0022f * frame.Showing;

            if (glint > 0.0001f)
            {
                float offUp = MathF.Abs(2 * facing - sinDown) - sunUp;
                float common = offUp * offUp / spreadUp2;
                if (common < 12)
                {
                    float light = glint * fresnel * MathF.Exp(-0.5f * common);
                    float k = -0.5f / spreadAcross2;
                    float red = reflectedAcross + split, blue = reflectedAcross - split;
                    r += light * MathF.Exp(k * red * red);
                    g += light * frame.SunG * 0.88f * MathF.Exp(k * reflectedAcross * reflectedAcross);
                    b += light * frame.SunB * 0.85f * MathF.Exp(k * blue * blue);
                }
            }

            // Haze takes the far water into the sky, so the horizon is not a cut edge.
            float haze = 0.75f * MathF.Exp(-down * 95);
            if (haze > 0.01f)
            {
                Sky(MathF.Abs(across), 0.5f, out float hr, out float hg, out float hb);
                r += (hr * 0.62f - r) * haze;
                g += (hg * 0.62f - g) * haze;
                b += (hb * 0.62f - b) * haze;
            }

            Glare(frame, (dx * dx + dyGlare * dyGlare) / (_sunRadius * _sunRadius), ref r, ref g, ref b);
            Write(frame, x, y, r, g, b);
        }
    }

    /// <summary>The light a lens and an eye scatter round something this bright: fierce at the rim, faint for a long way out.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Glare(Frame frame, float far2, ref float r, ref float g, ref float b)
    {
        float near = 1 / (1 + 0.42f * far2), wide = 1 / (1 + 0.022f * far2);
        near = near * near * 0.85f * frame.Showing;
        wide = wide * wide * 0.05f * frame.Showing;
        r += near + wide;
        g += near * frame.SunG * 0.80f + wide * frame.SunG * 0.86f;
        b += near * frame.SunB * 0.55f + wide * frame.SunB * 0.75f;
    }

    /// <summary>Exposes a pixel as film would, rolling off into white, with just enough grain to hide the steps between dark shades.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Write(Frame frame, int x, int y, float r, float g, float b)
    {
        float grain = _noise[(x * 73 + y * 1181 + ((x * y) >> 3) + frame.NoiseShift) & 4095];
        frame.Pixels[y * _width + x] = unchecked((int)0xFF000000)
            | Film(r * frame.Exposure, grain) << 16 | Film(g * frame.Exposure, grain) << 8 | Film(b * frame.Exposure, grain);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Film(float v, float grain)
    {
        v = v * (2.51f * v + 0.03f) / (v * (2.43f * v + 0.59f) + 0.14f);
        return (int)Math.Clamp(255 * MathF.Sqrt(v) + 0.5f + grain, 0, 255);
    }

    private void DrawStars(Frame frame, float rise)
    {
        float night = Smooth(0, 0.12f, rise) * (1 - Smooth(0.3f, 0.85f, rise));
        if (night <= 0) return;
        foreach ((int cx, int cy, float size, float light, float rate, float phase) in _stars)
        {
            float low = (float)cy / _horizon;
            float strength = 255 * light * night * (1 - low * low) * (1 - _cloud[cy * _width + cx])
                * (1 + (0.1f + 0.3f * low) * MathF.Sin(frame.Seconds * rate + phase));
            for (int y = Math.Max(0, cy - 2); y <= Math.Min(_horizon - 1, cy + 2); y++)
            {
                for (int x = Math.Max(0, cx - 2); x <= Math.Min(_width - 1, cx + 2); x++)
                {
                    int add = (int)(strength * MathF.Exp(-((x - cx) * (x - cx) + (y - cy) * (y - cy)) / (size * size)));
                    int was = frame.Pixels[y * _width + x];
                    frame.Pixels[y * _width + x] = unchecked((int)0xFF000000) | Math.Min(255, (was >> 16 & 255) + add) << 16
                        | Math.Min(255, (was >> 8 & 255) + add) << 8 | Math.Min(255, (was & 255) + add);
                }
            }
        }
    }

    // ---- The sky ----

    private static float SkyRow(float angle) => MathF.Sqrt(Math.Clamp(angle / SkyTop, 0, 1)) * (SkyRows - 1);

    /// <summary>The sky's light, by the angle round from the sun and the row <see cref="SkyRow"/> gave.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Sky(float across, float row, out float r, out float g, out float b)
    {
        float column = MathF.Min(MathF.Sqrt(across / 1.6f), 0.9999f) * (SkyColumns - 1);
        row = MathF.Min(row, SkyRows - 1.001f);
        int c = (int)column, l = (int)row;
        float fc = column - c, fl = row - l;
        int i = (l * SkyColumns + c) * 3, j = i + SkyColumns * 3;
        float a00 = (1 - fc) * (1 - fl), a10 = fc * (1 - fl), a01 = (1 - fc) * fl, a11 = fc * fl;
        r = _sky[i] * a00 + _sky[i + 3] * a10 + _sky[j] * a01 + _sky[j + 3] * a11;
        g = _sky[i + 1] * a00 + _sky[i + 4] * a10 + _sky[j + 1] * a01 + _sky[j + 4] * a11;
        b = _sky[i + 2] * a00 + _sky[i + 5] * a10 + _sky[j + 2] * a01 + _sky[j + 5] * a11;
    }

    private void BuildSky(float elevation) => Parallel.For(0, SkyRows, _threads, row => BuildSkyRow(row, elevation));

    /// <summary>Follows each line of sight out through the air, adding up the sunlight scattered into it along the way.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void BuildSkyRow(int row, float elevation)
    {
        float part = (float)row / (SkyRows - 1);
        float angle = part * part * SkyTop + 0.001f;
        float sin = MathF.Sin(angle), cos = MathF.Cos(angle);
        float sunSin = MathF.Sin(elevation), sunCos = MathF.Cos(elevation);
        const float Start = Ground + 0.02f;
        float length = -Start * sin + MathF.Sqrt(Start * Start * sin * sin + Top * Top - Start * Start);
        Span<float> sun = stackalloc float[3], through = stackalloc float[3], total = stackalloc float[3];

        for (int column = 0; column < SkyColumns; column++)
        {
            float round = (float)column / (SkyColumns - 1);
            float cosRound = MathF.Cos(round * round * 1.6f);
            float toSun = sin * sunSin + cos * sunCos * cosRound;
            float rayleighPhase = 0.0597f * (1 + toSun * toSun);
            float miePhase = 0.0796f * (1 - MieG * MieG) / MathF.Pow(1 + MieG * MieG - 2 * MieG * toSun, 1.5f);
            through.Fill(1);
            total.Clear();
            float before = 0;
            for (int step = 0; step < SkySteps; step++)
            {
                float end = (step + 1f) / SkySteps;
                end = end * end * length; // Short steps first: the air is thickest here.
                float size = end - before, at = before + size / 2;
                before = end;
                float radius = MathF.Sqrt(Start * Start + at * at + 2 * Start * at * sin);
                float height = MathF.Max(radius - Ground, 0);
                float sunAngle = (Start * sunSin + at * toSun) / radius;
                Transmit(height, sunAngle, sun);
                float air = MathF.Exp(-height / RayleighHeight), dust = MathF.Exp(-height / MieHeight);
                float ozone = MathF.Max(0, 1 - MathF.Abs(height - 25) / 15);

                // Light scattered more than once, which reaches into the Earth's shadow and keeps twilight blue.
                float again = 0.016f * Smooth(-0.17f, 0.10f, sunAngle);
                for (int c = 0; c < 3; c++)
                {
                    float scatter = _rayleigh[c] * air;
                    float fade = MathF.Exp(-(scatter + MieExtinct * dust + _ozone[c] * ozone) * size);
                    float light = (scatter * rayleighPhase + MieScatter * dust * miePhase) * sun[c] + (scatter + MieScatter * dust) * again * (c == 0 ? 0.55f : c == 1 ? 0.8f : 1.25f);
                    total[c] += through[c] * light * size * (1 + fade) / 2;
                    through[c] *= fade;
                }
            }

            int i = (row * SkyColumns + column) * 3;
            _sky[i] = total[0] + 0.00010f;
            _sky[i + 1] = total[1] + 0.00016f;
            _sky[i + 2] = total[2] + 0.00034f;
        }
    }

    /// <summary>How much sunlight reaches a height (km), by the sine of the sun's elevation there.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transmit(float height, float sine, Span<float> result)
    {
        float[] lut = _transmittance.Value;
        float h = MathF.Sqrt(Math.Clamp(height / (Top - Ground), 0, 0.9999f)) * (LutHeights - 1);
        float a = Math.Clamp((sine + 0.2f) / 0.7f, 0, 0.9999f) * (LutAngles - 1);
        int hi = (int)h, ai = (int)a;
        float fh = h - hi, fa = a - ai;
        int i = (hi * LutAngles + ai) * 3, j = i + LutAngles * 3;
        for (int c = 0; c < 3; c++)
        {
            result[c] = (lut[i + c] * (1 - fa) + lut[i + c + 3] * fa) * (1 - fh) + (lut[j + c] * (1 - fa) + lut[j + c + 3] * fa) * fh;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static float[] BuildTransmittance()
    {
        float[] lut = new float[LutHeights * LutAngles * 3];
        for (int h = 0; h < LutHeights; h++)
        {
            float part = (float)h / (LutHeights - 1);
            float start = Ground + part * part * (Top - Ground);
            for (int a = 0; a < LutAngles; a++)
            {
                float sine = a / (LutAngles - 1f) * 0.7f - 0.2f;
                float length = -start * sine + MathF.Sqrt(MathF.Max(0, start * start * sine * sine + Top * Top - start * start));
                float lowest = sine < 0 ? start * MathF.Sqrt(1 - sine * sine) - Ground : 1;
                float clear = Smooth(-9, 3, lowest); // The edge of the Earth's shadow, softened by the air it grazes.
                float air = 0, dust = 0, ozone = 0;
                const int Steps = 48;
                for (int s = 0; s < Steps; s++)
                {
                    float at = (s + 0.5f) / Steps * length;
                    float height = MathF.Max(0, MathF.Sqrt(start * start + at * at + 2 * start * at * sine) - Ground);
                    air += MathF.Exp(-height / RayleighHeight);
                    dust += MathF.Exp(-height / MieHeight);
                    ozone += MathF.Max(0, 1 - MathF.Abs(height - 25) / 15);
                }

                for (int c = 0; c < 3; c++)
                {
                    lut[(h * LutAngles + a) * 3 + c] = clear * MathF.Exp(-(_rayleigh[c] * air + MieExtinct * dust + _ozone[c] * ozone) * length / Steps);
                }
            }
        }

        return lut;
    }

    // ---- Clouds: a thin, broken sheet, seen in perspective ----

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void BuildClouds(int y)
    {
        float angle = (_horizon - y - 0.5f) * _radiansPerPixel;
        float distance = 1 / MathF.Tan(angle + 0.045f); // The sheet curves down with the Earth, so it never gets endlessly far.
        for (int x = 0; x < _width; x++)
        {
            float across = (x + 0.5f - _sunX) * _radiansPerPixel;
            float u = distance * MathF.Sin(across) * 1.15f + 7.3f, v = distance * MathF.Cos(across) * 1.15f + 3.1f;
            float here = CloudAt(u, v);
            if (here <= 0) continue;

            // Less of it overhead, where the app's name is.
            float fade = Smooth(0, 0.03f, angle) * (1 - 0.75f * Smooth(0.16f, 0.42f, angle));
            int i = y * _width + x;
            _cloud[i] = here * fade;
            float towardsSun = CloudAt(u - 0.10f * MathF.Sin(across), v + 0.16f);
            _cloudLight[i] = MathF.Exp(-1.5f * towardsSun) * (1 - 0.35f * here);
        }
    }

    private static float CloudAt(float u, float v)
    {
        float bend = Fractal(u * 0.35f + 11, v * 0.35f, 2) - 0.5f;
        float n = Fractal(u * 0.75f + bend * 2.2f, v * 1.1f + bend * 1.4f, 6);
        float patches = Fractal(u * 0.22f + 40, v * 0.22f + 9, 2);
        float d = Smooth(0.47f, 0.80f, n + (patches - 0.5f) * 0.55f);
        return d * 0.9f;
    }

    private static float Fractal(float x, float y, int octaves)
    {
        float sum = 0, size = 0.5f, all = 0;
        for (int i = 0; i < octaves; i++)
        {
            float fx = MathF.Floor(x), fy = MathF.Floor(y);
            int ix = (int)fx, iy = (int)fy;
            float tx = x - fx, ty = y - fy;
            tx = tx * tx * tx * (tx * (tx * 6 - 15) + 10);
            ty = ty * ty * ty * (ty * (ty * 6 - 15) + 10);
            float a = Hash(ix, iy), b = Hash(ix + 1, iy), c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
            sum += size * (a + (b - a) * tx + (c - a) * ty + (a - b - c + d) * tx * ty);
            all += size;
            size *= 0.52f;
            (x, y) = (x * 1.62f + y * 1.18f + 5.2f, y * 1.62f - x * 1.18f + 1.3f); // Turned as well as shrunk, so no grid shows.
        }

        return sum / all;
    }

    private static float Hash(int x, int y)
    {
        uint n = unchecked((uint)(x * 374761393 + y * 668265263));
        n = (n ^ (n >> 13)) * 1274126177;
        return ((n ^ (n >> 16)) & 0xFFFFFF) / 16777216f;
    }

    // ---- Waves: the slopes of a patch of sea that repeats without a seam ----

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static (float[] X, float[] Z) BuildWaves()
    {
        Random random = new(42);
        float[] slopeX = new float[WaveSize * WaveSize], slopeZ = new float[WaveSize * WaveSize];
        const int Count = 44;
        (int X, int Z, float Phase, float Size)[] waves = new (int, int, float, float)[Count];
        for (int i = 0; i < Count; i++)
        {
            float length = 2.5f * MathF.Pow(9, random.NextSingle()), turn = (random.NextSingle() - 0.5f) * 2.3f;
            waves[i] = ((int)MathF.Round(length * MathF.Sin(turn)), Math.Max(1, (int)MathF.Round(length * MathF.Cos(turn))),
                random.NextSingle() * MathF.Tau, MathF.Pow(length, -0.25f));
        }

        float[] sines = new float[WaveSize];
        for (int i = 0; i < WaveSize; i++) sines[i] = MathF.Sin(i * MathF.Tau / WaveSize);
        float total = 0;
        foreach ((int kx, int kz, float phase, float size) in waves)
        {
            float k = MathF.Sqrt(kx * kx + kz * kz);
            int shift = (int)(phase / MathF.Tau * WaveSize);
            for (int z = 0; z < WaveSize; z++)
            {
                for (int x = 0; x < WaveSize; x++)
                {
                    float s = size * sines[(kx * x + kz * z + shift) & (WaveSize - 1)];
                    slopeX[z * WaveSize + x] += s * kx / k;
                    slopeZ[z * WaveSize + x] += s * kz / k;
                }
            }

            total += size * size / 2;
        }

        float level = 1 / MathF.Sqrt(total);
        for (int i = 0; i < slopeX.Length; i++)
        {
            slopeX[i] *= level;
            slopeZ[i] *= level;
        }

        return (slopeX, slopeZ);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Wave(float[] waveX, float[] waveZ, float u, float v, out float x, out float z)
    {
        u = (u + 64) * WaveSize;
        v = (v + 64) * WaveSize;
        float fu = MathF.Floor(u), fv = MathF.Floor(v);
        int iu = (int)fu, iv = (int)fv;
        fu = u - fu;
        fv = v - fv;
        const int Mask = WaveSize - 1;
        int top = (iv & Mask) * WaveSize, bottom = ((iv + 1) & Mask) * WaveSize, left = iu & Mask, right = (iu + 1) & Mask;
        float a = (1 - fu) * (1 - fv), b = fu * (1 - fv), c = (1 - fu) * fv, d = fu * fv;
        x = waveX[top + left] * a + waveX[top + right] * b + waveX[bottom + left] * c + waveX[bottom + right] * d;
        z = waveZ[top + left] * a + waveZ[top + right] * b + waveZ[bottom + left] * c + waveZ[bottom + right] * d;
    }

    /// <summary>0 at <paramref name="from"/>, 1 at <paramref name="to"/>, eased between; either may be the larger.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Smooth(float from, float to, float value)
    {
        float t = Math.Clamp((value - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
