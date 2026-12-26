namespace Loupedeck.AgentKeysPlugin
{
    using System;
    using System.Collections.Concurrent;

    using AgentKeys.Core;

    // Draws the keys in the size that the service asks for (116, 143 and 80 px on MX Creative Keypad).
    // From the top: avatar 58% of the height, name, state band 24%.
    internal static class KeyImages
    {
        private const String Font = "Helvetica Neue"; // part of macOS, has all Polish letters
        private const String BandFont = "BrownLogitechPan-Bold"; // part of the Logi service, the bold font of its own keys
        private const String EmojiFont = "Apple Color Emoji"; // draws one emoji, but no letters
        private const Double BandTop = 0.76;

        private static readonly ConcurrentDictionary<(String Id, String Initials, Int32 Side), BitmapImage> Avatars = new();

        // phase: 0 to 1, the place in one cycle of the three dots.
        public static BitmapImage Agent(PluginImageSize size, Texts texts, AgentView view, Double phase)
        {
            using var builder = new BitmapBuilder(size);
            var width = builder.Width;
            var height = builder.Height;
            builder.Clear(Color(Palette.Black));

            var side = Px(height * 0.58);
            builder.DrawImage(Avatar(view, side), (width - side) / 2, 0);
            Line(builder, KeyText.WithoutEmoji(view.Name), height * 0.555, height * 0.73, BitmapColor.White, Font);

            var band = Palette.Band(view.Status);
            builder.FillRectangle(0, Px(height * BandTop), width, height - Px(height * BandTop), Color(band));
            if (view.Status == AgentStatus.Working)
            {
                Dots(builder, phase);
            }
            else
            {
                BandText(builder, view.Age ?? texts.OnKey(view.Status), band);
            }

            return builder.ToImage();
        }

        public static BitmapImage ShowOpenBot(PluginImageSize size, Texts texts, Problem problem)
        {
            using var builder = new BitmapBuilder(size);
            var width = builder.Width;
            var height = builder.Height;
            builder.Clear(Color(Palette.Black));

            var state = texts.OnKey(problem);
            var bottom = state.Length == 0 ? height : Px(height * BandTop);
            var words = texts.ShowOpenBot.Split(' ', 2);
            var (_, font) = KeyText.Fit(words[1], width - (2 * Margin(width)), Px(height * 0.22), 6);
            builder.DrawText(String.Join("\n", words), Margin(width), 0, width - (2 * Margin(width)), bottom, BitmapColor.White, font, Px(font * 1.15), fontName: Font);
            if (state.Length > 0)
            {
                var band = problem == Problem.NoAnswer ? Palette.Red : Palette.Grey;
                builder.FillRectangle(0, bottom, width, height - bottom, Color(band));
                BandText(builder, state, band);
            }

            return builder.ToImage();
        }

        // Initials in a circle until the plugin has real avatars. The colour comes from the agent id.
        // A name with only emoji has no letters: the circle shows the first emoji.
        private static BitmapImage Avatar(AgentView view, Int32 side) =>
            Avatars.GetOrAdd((view.Id, KeyText.OnlyEmoji(view.Name) ?? KeyText.Initials(view.Name), side), key =>
            {
                using var builder = new BitmapBuilder(side, side);
                builder.Clear(Color(Palette.Black));
                Smooth(builder, 0, 0, side, side, Palette.Black, (big, scale) =>
                    big.FillCircle(side * scale / 2f, side * scale / 2f, side * scale * 0.43f, Color(Palette.Avatar(key.Id))));
                var (text, font) = KeyText.Fit(key.Initials, Px(side * 0.66), Px(side * 0.40), 6);
                var up = Px(side * 0.085); // DrawText puts the letters below the middle
                builder.DrawText(text, 0, -up, side, side, BitmapColor.White, font, Px(font * 1.15), fontName: KeyText.OnlyEmoji(text) == null ? Font : EmojiFont);
                return builder.ToImage();
            });

        // Three dots: each one grows and gets brighter when its turn comes.
        private static void Dots(BitmapBuilder builder, Double phase)
        {
            var top = Px(builder.Height * BandTop);
            var band = (builder.Height * 0.965) - top;
            Smooth(builder, 0, top, builder.Width, builder.Height - top, Palette.Blue, (big, scale) =>
            {
                for (var i = 0; i < 3; i++)
                {
                    var wave = Math.Max(0, Math.Cos(2 * Math.PI * (phase - (i / 3.0))));
                    var shade = (Int32)(150 + (105 * wave));
                    big.FillCircle(
                        (Single)(scale * ((builder.Width / 2.0) + ((i - 1) * band * 0.72))),
                        (Single)(scale * band / 2),
                        (Single)(scale * band * 0.23 * (0.75 + (0.65 * wave))),
                        new BitmapColor(shade, shade, 255));
                }
            });
        }

        // FillCircle has hard edges. So draw larger and make it smaller by half, twice.
        private static void Smooth(BitmapBuilder target, Int32 x, Int32 y, Int32 width, Int32 height, Rgb background, Action<BitmapBuilder, Int32> draw)
        {
            using var big = new BitmapBuilder(width * 4, height * 4);
            big.Clear(Color(background));
            draw(big, 4);
            using var half = new BitmapBuilder(width * 2, height * 2);
            half.DrawImage(big.ToImage(), 0, 0, width * 2, height * 2);
            target.DrawImage(half.ToImage(), x, y, width, height);
        }

        // One centred line, at most 16 px on a 116 px key. A long name gets smaller letters, then "…".
        private static void Line(BitmapBuilder builder, String text, Double top, Double bottom, BitmapColor color, String fontName)
        {
            var height = builder.Height;
            var margin = Margin(builder.Width);
            var inner = builder.Width - (2 * margin);
            var (fitted, font) = KeyText.Fit(text, inner, (Int32)(height * 0.145), Px(height * 0.1));
            builder.DrawText(fitted, margin, Px(top), inner, Px(bottom) - Px(top), color, font, Px(font * 1.15), fontName: fontName);
        }

        // The bold word on the band. For letters outside Latin-1, such as "ł" and "ę", the service replaces the bold font with
        // a thin one. So those words are drawn four times, a quarter of a pixel apart.
        private static void BandText(BitmapBuilder builder, String text, Rgb band)
        {
            var ink = Color(Palette.On(band));
            var top = builder.Height * BandTop;
            var bottom = builder.Height * 0.965;
            if (text.All(letter => letter <= 0xFF))
            {
                Line(builder, text, top, bottom, ink, BandFont);
                return;
            }

            Smooth(builder, 0, Px(top), builder.Width, builder.Height - Px(top), band, (big, scale) =>
            {
                var margin = Margin(builder.Width);
                var inner = builder.Width - (2 * margin);
                var (fitted, font) = KeyText.Fit(text, inner - 1, (Int32)(builder.Height * 0.145), Px(builder.Height * 0.1));
                for (var shift = -2; shift < 2; shift++)
                {
                    big.DrawText(fitted, (margin * scale) + shift, 0, inner * scale, (Px(bottom) - Px(top)) * scale, ink, font * scale, Px(font * scale * 1.15), fontName: Font);
                }
            });
        }

        private static Int32 Margin(Int32 width) => Math.Max(2, width / 30);

        private static Int32 Px(Double value) => (Int32)Math.Round(value);

        private static BitmapColor Color(Rgb rgb) => new(rgb.R, rgb.G, rgb.B);
    }
}
