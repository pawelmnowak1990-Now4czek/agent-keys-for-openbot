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

        // The sizes of one character in the picture files (assets/avatars), for keys of 80, 116 and 143 px.
        private static readonly Int32[] Sides = [.. Portrait.Sides];

        private static readonly ConcurrentDictionary<Int32, BitmapImage> Sheets = new();
        private static readonly ConcurrentDictionary<(Character Character, Int32 Side), BitmapImage> Characters = new();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Portrait, ConcurrentDictionary<Int32, BitmapImage>> Portraits = new();
        private static readonly ConcurrentDictionary<(String Id, String Initials, Int32 Side), BitmapImage> Initials = new();

        // phase: 0 to 1, the place in one cycle of the three dots.
        // folder: the key opens the page of the agent, so the Logi service draws its folder mark over the top edge.
        // back: on the page of the agent, with an arrow, because the key goes back to the list.
        public static BitmapImage Agent(PluginImageSize size, Texts texts, AgentView view, Double phase, Boolean folder = false, Boolean back = false, Rgb? bandColor = null)
        {
            using var builder = new BitmapBuilder(size);
            var width = builder.Width;
            var height = builder.Height;
            builder.Clear(Color(Palette.Black));

            var side = Px(height * (folder ? 0.46 : 0.58));
            if (back)
            {
                BackArrow(builder, view.Portrait, view.Character, view.Id, view.Name);
            }
            else
            {
                builder.DrawImage(Avatar(view.Portrait, view.Character, view.Id, view.Name, side), (width - side) / 2, folder ? Px(height * 0.11) : 0);
            }

            Line(builder, KeyText.WithoutEmoji(view.Name), height * 0.555, height * 0.73, BitmapColor.White, Font);

            var band = bandColor ?? Palette.Band(view.Status);
            builder.FillRectangle(0, Px(height * BandTop), width, height - Px(height * BandTop), Color(band));
            if (view.Status == AgentStatus.Working)
            {
                Dots(builder, phase, view.Works);
            }
            else
            {
                BandText(builder, texts.OnKey(view), band);
            }

            // The small avatar of a "back" key is in this corner.
            if (view.Queued > 0 && !back)
            {
                Badge(builder, view.Queued > 9 ? "9+" : $"+{view.Queued}");
            }

            return builder.ToImage();
        }

        // The key of an agent while the user talks to it: what goes on, and then the words, or their start.
        public static BitmapImage Spoken(PluginImageSize size, Texts texts, AgentView agent, VoiceView spoken)
        {
            if (spoken.State is not (VoiceState.Text or VoiceState.Problem))
            {
                var label = spoken.State == VoiceState.Sent ? texts.OnKey(SendOutcome.Sent) : texts.OnKey(spoken);
                return Agent(size, texts, agent with { Status = AgentStatus.Ready, Age = label }, 0, bandColor: spoken.State == VoiceState.Listening ? Palette.Red : spoken.State == VoiceState.Sent ? Palette.Green : Palette.Grey);
            }

            using var builder = new BitmapBuilder(size);
            builder.Clear(Color(Palette.Black));
            var text = spoken.State == VoiceState.Problem ? texts.VoiceProblem(spoken.Problem) : spoken.Text;
            var letters = TextSize.All.FirstOrDefault(letters => KeyText.Wrap(text, letters.LineWidth).Count <= letters.LinesOnChoice) ?? TextSize.Medium;
            var lines = KeyText.Wrap(text, letters.LineWidth).ToList();
            if (lines.Count > letters.LinesOnChoice)
            {
                lines = [.. lines.Take(letters.LinesOnChoice - 1), "…"];
            }

            Lines(builder, lines.Select(line => new TextLine(line)).ToArray(), letters, Px(builder.Height * BandTop));
            Bottom(builder, spoken.State == VoiceState.Text ? texts.ClearIn(spoken.Seconds) : agent.Name, spoken.State == VoiceState.Text ? Palette.Red : Palette.Grey);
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

        // The key "Who waits". One agent: its own key. More: how many, and the first three faces. Nobody: a green mark, only when
        // the plugin is sure, and of how many agents. Else a grey cross, so a lost connection never looks like "all done".
        public static BitmapImage Waiting(PluginImageSize size, Texts texts, WaitingView waiting)
        {
            if (waiting.Agents.Count == 1 && waiting.Problem == Problem.None)
            {
                return Agent(size, texts, waiting.Agents[0], 0, folder: true);
            }

            using var builder = new BitmapBuilder(size);
            var width = builder.Width;
            var height = builder.Height;
            builder.Clear(Color(Palette.Black));
            if (waiting.Problem == Problem.None && waiting.Agents.Count > 1)
            {
                var number = waiting.Agents.Count.ToString();
                Smooth(builder, 0, Px(height * 0.06), width, Px(height * 0.39), Palette.Black, (big, scale) =>
                    big.DrawText(number, 0, 0, width * scale, Px(height * 0.37) * scale, BitmapColor.White, Px(height * 0.31) * scale, Px(height * 0.33) * scale, fontName: BandFont));
                var side = Px(height * 0.30);
                var faces = Math.Min(3, waiting.Agents.Count);
                for (var i = 0; i < faces; i++)
                {
                    var agent = waiting.Agents[i];
                    builder.DrawImage(Avatar(agent.Portrait, agent.Character, agent.Id, agent.Name, side), ((width - (faces * side)) / 2) + (i * side), Px(height * 0.455));
                }

                Bottom(builder, texts.OnKey(waiting), Palette.Amber);
                return builder.ToImage();
            }

            var calm = waiting.Problem == Problem.None && waiting.Sure;
            var ink = calm ? new BitmapColor(70, 190, 110) : new BitmapColor(120, 126, 138);
            Lines(builder, ink, Px(height * 0.56), calm ? [(0.33f, 0.34f, 0.45f, 0.46f), (0.45f, 0.46f, 0.69f, 0.20f)] : [(0.36f, 0.20f, 0.64f, 0.48f), (0.64f, 0.20f, 0.36f, 0.48f)]);
            if (calm)
            {
                Line(builder, texts.OfAgents(waiting.Seen), height * 0.57, height * 0.72, new BitmapColor(175, 175, 175), Font);
            }

            Bottom(builder, texts.OnKey(waiting), calm ? Palette.Slate : waiting.Problem == Problem.NoAnswer ? Palette.Red : Palette.Grey);
            return builder.ToImage();
        }

        // The key that opens the folder: four characters and the name. The Logi service draws its folder mark over the middle
        // of the top edge (40% of the width, 10.4% of the height), so the characters start below it.
        public static BitmapImage AvatarsFolder(PluginImageSize size, Texts texts) => Folder(size, texts.Avatars, 0, Palette.Slate);

        // The other folder has other characters and an amber band, so nobody takes one for the other.
        public static BitmapImage AgentsFolder(PluginImageSize size, Texts texts) => Folder(size, texts.AgentsGroup, 4, Palette.Amber);

        private static BitmapImage Folder(PluginImageSize size, String label, Int32 firstCharacter, Rgb band)
        {
            using var builder = new BitmapBuilder(size);
            var width = builder.Width;
            var height = builder.Height;
            builder.Clear(Color(Palette.Black));
            var side = Px(height * 0.32);
            for (var i = 0; i < 4; i++)
            {
                builder.DrawImage(OneCharacter(Character.Queue[firstCharacter + i], side), (width / 2) + ((i % 2) - 1) * side, Px(height * 0.115) + (i / 2 * side));
            }

            Bottom(builder, label, band);
            return builder.ToImage();
        }

        // One key in the folder.
        public static BitmapImage Picker(PluginImageSize size, PickerTile tile)
        {
            using var builder = new BitmapBuilder(size);
            var width = builder.Width;
            var height = builder.Height;
            builder.Clear(Color(Palette.Black));

            var side = Px(height * 0.58);
            if (tile.Kind == PickerTileKind.Back)
            {
                BackArrow(builder, tile.Portrait, tile.Character, tile.AgentId, tile.Name);
            }
            else
            {
                builder.DrawImage(Avatar(tile.Portrait, tile.Character, tile.AgentId, tile.Name, side), (width - side) / 2, 0);
            }

            if (tile.Name.Length > 0)
            {
                Line(builder, KeyText.WithoutEmoji(tile.Name), height * 0.555, height * 0.73, BitmapColor.White, Font);
            }

            // A white band marks the present choice: the other colours mean a state of an agent.
            if (tile.Label.Length > 0)
            {
                Bottom(builder, tile.Label, tile.Selected ? Palette.White : Palette.Slate);
            }

            return builder.ToImage();
        }

        // An arrow to the left and a small avatar.
        private static void BackArrow(BitmapBuilder builder, Portrait portrait, Character character, String id, String name)
        {
            var (width, height) = (builder.Width, builder.Height);
            var side = Px(height * 0.58);
            var small = Px(side * 0.68);
            builder.DrawImage(Avatar(portrait, character, id, name, small), Px(width * 0.94) - small, (side - small) / 2);
            Smooth(builder, 0, 0, Px(width * 0.45), side, Palette.Black, (big, scale) =>
            {
                var tip = (X: width * 0.10f * scale, Y: side * scale / 2f);
                var arm = height * 0.12f * scale;
                var stroke = height * 0.045f * scale;
                big.DrawLine(tip.X, tip.Y, tip.X + (2.4f * arm), tip.Y, BitmapColor.White, stroke);
                foreach (var up in new[] { -1, 1 })
                {
                    big.DrawLine(tip.X, tip.Y, tip.X + arm, tip.Y + (up * arm), BitmapColor.White, stroke);
                    big.FillCircle(tip.X + arm, tip.Y + (up * arm), stroke / 2, BitmapColor.White);
                }

                big.FillCircle(tip.X, tip.Y, stroke / 2, BitmapColor.White);
                big.FillCircle(tip.X + (2.4f * arm), tip.Y, stroke / 2, BitmapColor.White);
            });
        }

        // A place that no agent has yet.
        public static BitmapImage FreeSlot(PluginImageSize size, Texts texts, Int32 number)
        {
            using var builder = new BitmapBuilder(size);
            builder.Clear(Color(Palette.Black));
            Lines(builder, KeyText.Wrap(texts.FreeSlot(number), TextSize.Large.LineWidth).Select(line => new TextLine(line, true)).ToArray(), TextSize.Large, builder.Height);
            return builder.ToImage();
        }

        // One key of the page of one agent.
        public static BitmapImage Page(PluginImageSize size, PageTile tile)
        {
            using var builder = new BitmapBuilder(size);
            var width = builder.Width;
            var height = builder.Height;
            builder.Clear(Color(Palette.Black));
            var middle = Px(height * BandTop);
            switch (tile.Kind)
            {
                case PageTileKind.Text:
                    Lines(builder, tile.Lines, tile.Size, height);
                    return builder.ToImage();
                case PageTileKind.Choice:
                    Lines(builder, tile.Lines, tile.Size, middle);
                    break;
                case PageTileKind.Value:
                    var text = tile.Lines[0].Text;
                    var (_, font) = KeyText.Fit(text, width - (2 * Margin(width)), Px(height * 0.32), 8);
                    builder.DrawText(text, Margin(width), 0, width - (2 * Margin(width)), middle, BitmapColor.White, font, Px(font * 1.15), fontName: Font);
                    break;
                case PageTileKind.Approve:
                    Symbol(builder, middle, (0.32f, 0.42f, 0.45f, 0.55f), (0.45f, 0.55f, 0.70f, 0.25f));
                    break;
                case PageTileKind.Decline:
                    Symbol(builder, middle, (0.36f, 0.25f, 0.64f, 0.53f), (0.64f, 0.25f, 0.36f, 0.53f));
                    break;
                case PageTileKind.Talk or PageTileKind.SendNow:
                    Smooth(builder, 0, 0, width, middle, Palette.Black, (big, scale) =>
                    {
                        var (w, h, stroke) = (width * scale, height * scale, height * 0.045f * scale);
                        var body = tile.Active ? Color(Palette.Red) : BitmapColor.White;
                        big.FillCircle(w / 2f, h * 0.22f, w * 0.095f, body);
                        big.FillCircle(w / 2f, h * 0.36f, w * 0.095f, body);
                        big.DrawLine(w / 2f, h * 0.22f, w / 2f, h * 0.36f, body, w * 0.19f);
                        for (var step = 0; step <= 24; step++)
                        {
                            var angle = Math.PI * step / 24;
                            big.FillCircle((Single)((w / 2f) + (Math.Cos(angle) * w * 0.17)), (Single)((h * 0.36) + (Math.Sin(angle) * h * 0.17)), stroke / 2, BitmapColor.White);
                        }

                        big.DrawLine(w / 2f, h * 0.53f, w / 2f, h * 0.62f, BitmapColor.White, stroke);
                    });
                    break;
                case PageTileKind.OpenChat:
                    Symbol(builder, middle, (0.35f, 0.54f, 0.65f, 0.24f), (0.45f, 0.24f, 0.65f, 0.24f), (0.65f, 0.24f, 0.65f, 0.44f));
                    break;
                default:
                    return builder.ToImage();
            }

            var band = tile.Kind == PageTileKind.SendNow ? Palette.Green : tile.Kind == PageTileKind.Talk ? tile.Active ? Palette.Red : Palette.Slate : !tile.Active ? Palette.Grey : tile.Kind == PageTileKind.Approve ? Palette.Green : tile.Kind == PageTileKind.Decline ? Palette.Red : Palette.Slate;
            Bottom(builder, tile.Label, band);
            return builder.ToImage();
        }

        // Lines of text in the middle of the area. The service has no bold font with all letters, so each line is drawn four
        // times, a quarter of a pixel apart, like the words on the band.
        private static void Lines(BitmapBuilder builder, IReadOnlyList<TextLine> lines, TextSize size, Int32 height)
        {
            var count = lines.Count - lines.Reverse().TakeWhile(line => line.Text.Length == 0).Count();
            if (count == 0)
            {
                return;
            }

            Smooth(builder, 0, 0, builder.Width, height, Palette.Black, (big, scale) =>
            {
                var font = Px(builder.Height * size.Font * scale);
                var step = Px(builder.Height * size.Step * scale);
                var y = Math.Max(0, ((height * scale) - (count * step)) / 2) - scale;
                foreach (var line in lines.Take(count))
                {
                    for (var shift = -2; shift < 2 && line.Text.Length > 0; shift++)
                    {
                        big.DrawText(line.Text, shift, y, builder.Width * scale, step, line.Small ? new BitmapColor(175, 175, 175) : BitmapColor.White, font, step, fontName: Font);
                    }

                    y += step;
                }
            });
        }

        // Lines with round ends. The numbers are parts of the width and the height of the key.
        private static void Symbol(BitmapBuilder builder, Int32 bottom, params (Single X1, Single Y1, Single X2, Single Y2)[] lines) => Lines(builder, BitmapColor.White, bottom, lines);

        private static void Lines(BitmapBuilder builder, BitmapColor ink, Int32 bottom, (Single X1, Single Y1, Single X2, Single Y2)[] lines) =>
            Smooth(builder, 0, 0, builder.Width, bottom, Palette.Black, (big, scale) =>
            {
                var (width, height, stroke) = (builder.Width * scale, builder.Height * scale, builder.Height * 0.05f * scale);
                foreach (var (x1, y1, x2, y2) in lines)
                {
                    big.DrawLine(x1 * width, y1 * height, x2 * width, y2 * height, ink, stroke);
                    big.FillCircle(x1 * width, y1 * height, stroke / 2, ink);
                    big.FillCircle(x2 * width, y2 * height, stroke / 2, ink);
                }
            });

        private static void Bottom(BitmapBuilder builder, String text, Rgb band)
        {
            builder.FillRectangle(0, Px(builder.Height * BandTop), builder.Width, builder.Height - Px(builder.Height * BandTop), Color(band));
            BandText(builder, text, band);
        }

        // The avatar from OpenBot, else a character, else initials.
        private static BitmapImage Avatar(Portrait portrait, Character character, String id, String name, Int32 side) =>
            (portrait == null ? null : Portraits.GetValue(portrait, _ => new()).GetOrAdd(side, _ => OnePortrait(portrait, side)))
            ?? (character == null ? InitialsInCircle(id, name, side) : OneCharacter(character, side));

        // Null for a picture that the service cannot read. OpenBot gives a transparent background, the keys are black.
        private static BitmapImage OnePortrait(Portrait portrait, Int32 side)
        {
            try
            {
                using var builder = new BitmapBuilder(side, side);
                builder.Clear(Color(Palette.Black));
                var picture = BitmapImage.FromArray(portrait.Pictures[Sides.Contains(side) ? side : Sides[^1]]);
                builder.DrawImage(picture, 0, 0, side, side);
                return builder.ToImage();
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Cut from the picture with the same size, or from the largest one and then made smaller.
        private static BitmapImage OneCharacter(Character character, Int32 side) =>
            Characters.GetOrAdd((character, side), key =>
            {
                var cell = Sides.Contains(side) ? side : Sides[^1];
                using var cut = new BitmapBuilder(cell, cell);
                cut.Clear(Color(Palette.Black));
                cut.DrawImage(Sheets.GetOrAdd(cell, ReadSheet), -key.Character.Column * cell, -key.Character.Row * cell);
                if (cell == side)
                {
                    return cut.ToImage();
                }

                using var builder = new BitmapBuilder(side, side);
                builder.DrawImage(cut.ToImage(), 0, 0, side, side);
                return builder.ToImage();
            });

        private static BitmapImage ReadSheet(Int32 cell)
        {
            using var stream = typeof(KeyImages).Assembly.GetManifestResourceStream($"avatars-{cell}.png");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return BitmapImage.FromArray(memory.ToArray());
        }

        // For the agents after the last character. The colour comes from the agent id.
        // A name with only emoji has no letters: the circle shows the first emoji.
        private static BitmapImage InitialsInCircle(String id, String name, Int32 side) =>
            Initials.GetOrAdd((id, KeyText.OnlyEmoji(name) ?? KeyText.Initials(name), side), key =>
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

        // The messages that wait, in the right corner.
        private static void Badge(BitmapBuilder builder, String text)
        {
            var side = Px(builder.Height * 0.24);
            var (left, top) = (builder.Width - side - 1, 1);
            Smooth(builder, left, top, side, side, Palette.Black, (big, scale) =>
            {
                big.FillCircle(side * scale / 2f, side * scale / 2f, side * scale * 0.47f, BitmapColor.White);
                big.DrawText(text, 0, Px(side * scale * -0.04), side * scale, side * scale, Color(Palette.Ink), Px(side * scale * 0.52), Px(side * scale * 0.6), fontName: Font);
            });
        }

        // Three dots: each one grows and gets brighter when its turn comes. With a time, they are smaller and left of it.
        private static void Dots(BitmapBuilder builder, Double phase, String time)
        {
            var (middle, step, size) = time == null ? (0.5, 0.72, 0.23) : (0.235, 0.46, 0.15);
            var top = Px(builder.Height * BandTop);
            var band = (builder.Height * 0.965) - top;
            Smooth(builder, 0, top, builder.Width, builder.Height - top, Palette.Blue, (big, scale) =>
            {
                for (var i = 0; i < 3; i++)
                {
                    var wave = Math.Max(0, Math.Cos(2 * Math.PI * (phase - (i / 3.0))));
                    var shade = (Int32)(150 + (105 * wave));
                    big.FillCircle(
                        (Single)(scale * ((builder.Width * middle) + ((i - 1) * band * step))),
                        (Single)(scale * band * (time == null ? 0.5 : 0.56)), // the letters are a little below the middle
                        (Single)(scale * band * size * (0.75 + (0.65 * wave))),
                        new BitmapColor(shade, shade, 255));
                }
            });
            if (time != null)
            {
                var left = Px(builder.Width * 0.42);
                var room = builder.Width - left - Margin(builder.Width);
                var (fitted, font) = KeyText.Fit(time, room, (Int32)(builder.Height * 0.145), Px(builder.Height * 0.1));
                builder.DrawText(fitted, left, top, room, Px(builder.Height * 0.965) - top, BitmapColor.White, font, Px(font * 1.15), fontName: BandFont);
            }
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
