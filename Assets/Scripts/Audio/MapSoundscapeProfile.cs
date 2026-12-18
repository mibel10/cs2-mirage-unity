using System;

namespace CS2Prototype.Audio
{
    /// <summary>Original ambient sound design. Pure managed synthesis can run off the Unity thread.</summary>
    internal static class MapSoundscapeProfile
    {
        internal enum Palette { None, Mirage, Vertigo, Cache, Training, Astrolabio, DocaNove, Prisma, Horizonte, Reactor }

        internal const int SampleRate = 16000;
        internal const int LoopSeconds = 24;
        private const int SampleCount = SampleRate * LoopSeconds;
        private const int SeamLength = SampleRate / 2;
        private const double Tau = 2.0 * Math.PI;

        internal static Palette ForMap(string mapId) => mapId switch
        {
            "mirage" => Palette.Mirage,
            "vertigo" => Palette.Vertigo,
            "cache" => Palette.Cache,
            "training" => Palette.Training,
            "astrolabio" => Palette.Astrolabio,
            "doca9" => Palette.DocaNove,
            "prisma" => Palette.Prisma,
            "horizonte" => Palette.Horizonte,
            "reactor" => Palette.Reactor,
            _ => Palette.None
        };

        internal static float[] Render(Palette palette)
        {
            if (palette < Palette.Mirage || palette > Palette.Reactor)
                throw new ArgumentOutOfRangeException(nameof(palette));

            var samples = new float[SampleCount];
            var seam = new float[SeamLength];
            uint state = 0x2A6CD197u ^ ((uint)palette * 0x1DA93B31u);
            double air = 0, body = 0, floor = 0, high = 0;
            double energy = 0;
            for (int i = -SampleRate / 4; i < SampleCount + SeamLength; i++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                double noise = state * (2.0 / uint.MaxValue) - 1.0;
                // Cascading gentle bands; no clicks, sibilance or pitched cue in the bomb/step range.
                air += .098 * (noise - air);
                body += .044 * (air - body);
                floor += .013 * (body - floor);
                high += .20 * (air - high);
                if (i < 0) continue;

                double time = (double)i / SampleRate;
                double drift = Rise(time, 2, .12);
                double swell = Rise(time, 5, .34);
                double gust = Rise(time, 3, .67);
                double wind = air - body;
                double motor = body - floor;
                double water = (air - high) * .55 + motor * .82;
                double value = palette switch
                {
                    // Warm low, wind-like courtyard air; never a literal bird, step, or callout.
                    Palette.Mirage => wind * (.10 + .25 * drift * gust) + motor * .15,
                    // More open, buffeting air with a slowly passing city rumble beneath the roof.
                    Palette.Vertigo => wind * (.24 + .36 * swell * gust) + motor * (.26 + .38 * drift),
                    // Industrial ventilation with a gently rough rotor, not sharp factory impacts.
                    Palette.Cache => motor * .44 + wind * (.16 + .15 * swell) +
                        Sine(93, time, .42) * (.011 + .025 * drift),
                    // Dry indoor air; little motion so targets and practice feedback remain obvious.
                    Palette.Training => wind * .26 + motor * .35 +
                        Sine(120, time, .20) * (.013 + .008 * drift),
                    // Hollow observatory air, with smooth narrow mechanical movement in the distance.
                    Palette.Astrolabio => wind * (.065 + .12 * gust) + motor * .15 +
                        Sine(117, time, .25) * (.012 + .024 * drift) +
                        Sine(172, time, .43) * (.016 * swell * drift),
                    // Slow waves beneath the pier with a distant metallic resonance, not footfalls.
                    Palette.DocaNove => water * (.14 + .72 * swell * swell) +
                        Sine(136, time, .77) * (.018 * drift * drift) + motor * .17 +
                        Sine(68, time, .33) * (.010 * swell), // slow hull/water pressure
                    // Low electric shimmer, layered without sudden beeps or instrument-like notes.
                    Palette.Prisma => wind * .13 + motor * .09 +
                        (Sine(107, time, .21) + .31 * Sine(214, time, .56)) * (.014 + .022 * gust) +
                        Sine(163, time, .38) * (.008 + .018 * swell * drift) +
                        Sine(54, time, .11) * (.006 * drift), // low transformer bed
                    // An enclosed ventilation wash with a broad, low rolling swell.
                    Palette.Horizonte => wind * (.10 + .14 * swell) + motor * (.26 + .59 * drift * drift) +
                        Sine(74, time, .44) * (.024 * drift * gust) +
                        Sine(148, time, .78) * (.012 + .018 * drift) +
                        Sine(58, time, .19) * (.008 * swell), // deep duct pressure
                    Palette.Reactor => motor * (.38 + .18 * swell) + wind * .12 +
                        Sine(82, time, .31) * (.018 + .014 * drift) + Sine(164, time, .63) * .008 +
                        Sine(41, time, .52) * (.010 + .006 * swell), // reactor sub hum
                    _ => 0.0
                };

                if (i < SampleCount) samples[i] = (float)value;
                else seam[i - SampleCount] = (float)value;
            }

            for (int i = 0; i < SeamLength; i++)
            {
                // Continue the tail at the wrapped beginning, then blend into the original start.
                double mix = (double)i / SeamLength;
                mix *= mix * (3.0 - 2.0 * mix);
                samples[i] = (float)(seam[i] * (1.0 - mix) + samples[i] * mix);
            }

            foreach (float sample in samples) energy += sample * sample;
            // Common loudness target, with a smooth ceiling for unusually strong gusts.
            float gain = (float)(.105 / Math.Sqrt(energy / samples.Length));
            for (int i = 0; i < samples.Length; i++)
            {
                float sample = samples[i] * gain;
                samples[i] = sample / (1f + Math.Abs(sample) / .26f);
            }
            return samples;
        }

        private static double Rise(double seconds, int cycles, double phase) =>
            .5 - .5 * Math.Cos(Tau * (cycles * seconds / LoopSeconds + phase));

        private static double Sine(int frequency, double seconds, double phase) =>
            Math.Sin(Tau * (frequency * seconds + phase));
    }
}
