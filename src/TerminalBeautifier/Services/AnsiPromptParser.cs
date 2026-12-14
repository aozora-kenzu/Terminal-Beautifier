using System.Text;
using TerminalBeautifier.Models;

namespace TerminalBeautifier.Services;

public static class AnsiPromptParser
{
    private static readonly string[] Dimidium16 =
    [
        "#000000", "#CF494C", "#60B442", "#DB9C11",
        "#0575D8", "#AF5ED2", "#1DB6BB", "#BAB7B6",
        "#817E7E", "#FF643B", "#37E57B", "#FCCD1A",
        "#688DFD", "#ED6FE9", "#32E0FB", "#DEE3E4"
    ];

    public static IReadOnlyList<IReadOnlyList<PreviewSegment>> Parse(
        string ansiText,
        string defaultForegroundHex = "#BAB7B6")
    {
        var lines = new List<List<PreviewSegment>>();
        var currentLine = new List<PreviewSegment>();

        var fg = defaultForegroundHex;
        string? bg = null;
        var bold = false;
        var reverse = false;
        var sb = new StringBuilder();

        void FlushSegment()
        {
            if (sb.Length == 0) return;
            var effectiveFg = reverse ? (bg ?? "#141414") : fg;
            var effectiveBg = reverse ? fg : bg;
            currentLine.Add(new PreviewSegment(sb.ToString(), effectiveFg, effectiveBg, bold));
            sb.Clear();
        }

        void FlushLine()
        {
            FlushSegment();
            lines.Add(currentLine);
            currentLine = [];
        }

        var i = 0;
        while (i < ansiText.Length)
        {
            var ch = ansiText[i];

            if (ch == '\r')
            {
                i++;
                continue;
            }

            if (ch == '\n')
            {
                FlushLine();
                i++;
                continue;
            }

            if (ch == '\x1b' && i + 1 < ansiText.Length)
            {
                var next = ansiText[i + 1];
                if (next == '[')
                {
                    var end = i + 2;
                    while (end < ansiText.Length && (ansiText[end] < '@' || ansiText[end] > '~'))
                    {
                        end++;
                    }
                    if (end < ansiText.Length)
                    {
                        var finalByte = ansiText[end];
                        if (finalByte == 'm')
                        {
                            FlushSegment();
                            var paramStr = ansiText.Substring(i + 2, end - (i + 2));
                            ApplySgr(paramStr, defaultForegroundHex, ref fg, ref bg, ref bold, ref reverse);
                        }
                        i = end + 1;
                        continue;
                    }
                }
                else if (next == ']')
                {
                    // OSC sequence terminated by BEL (\x07) or ST (\x1b\\)
                    var end = i + 2;
                    while (end < ansiText.Length)
                    {
                        if (ansiText[end] == '\x07')
                        {
                            end++;
                            break;
                        }
                        if (ansiText[end] == '\x1b' && end + 1 < ansiText.Length && ansiText[end + 1] == '\\')
                        {
                            end += 2;
                            break;
                        }
                        end++;
                    }
                    i = end;
                    continue;
                }
            }

            // Skip control characters other than tab/space
            if (ch < ' ' && ch != '\t')
            {
                i++;
                continue;
            }

            sb.Append(ch);
            i++;
        }

        FlushSegment();
        if (currentLine.Count > 0 || lines.Count == 0)
        {
            lines.Add(currentLine);
        }

        return lines;
    }

    private static void ApplySgr(
        string paramStr,
        string defaultForegroundHex,
        ref string fg,
        ref string? bg,
        ref bool bold,
        ref bool reverse)
    {
        if (string.IsNullOrEmpty(paramStr))
        {
            fg = defaultForegroundHex;
            bg = null;
            bold = false;
            reverse = false;
            return;
        }

        var parts = paramStr.Split(';');
        var codes = new int[parts.Length];
        for (var idx = 0; idx < parts.Length; idx++)
        {
            codes[idx] = int.TryParse(parts[idx], out var parsed) ? parsed : 0;
        }

        for (var idx = 0; idx < codes.Length; idx++)
        {
            var code = codes[idx];
            switch (code)
            {
                case 0:
                    fg = defaultForegroundHex;
                    bg = null;
                    bold = false;
                    reverse = false;
                    break;
                case 1:
                    bold = true;
                    break;
                case 7:
                    reverse = true;
                    break;
                case 22:
                    bold = false;
                    break;
                case 27:
                    reverse = false;
                    break;
                case >= 30 and <= 37:
                    fg = Dimidium16[code - 30];
                    break;
                case 39:
                    fg = defaultForegroundHex;
                    break;
                case >= 40 and <= 47:
                    bg = Dimidium16[code - 40];
                    break;
                case 49:
                    bg = null;
                    break;
                case >= 90 and <= 97:
                    fg = Dimidium16[8 + (code - 90)];
                    break;
                case >= 100 and <= 107:
                    bg = Dimidium16[8 + (code - 100)];
                    break;
                case 38:
                case 48:
                    var isBg = code == 48;
                    if (idx + 1 < codes.Length && codes[idx + 1] == 5 && idx + 2 < codes.Length)
                    {
                        var hex = Xterm256ToHex(codes[idx + 2]);
                        if (isBg) bg = hex;
                        else fg = hex;
                        idx += 2;
                    }
                    else if (idx + 1 < codes.Length && codes[idx + 1] == 2 && idx + 4 < codes.Length)
                    {
                        var r = Math.Clamp(codes[idx + 2], 0, 255);
                        var g = Math.Clamp(codes[idx + 3], 0, 255);
                        var b = Math.Clamp(codes[idx + 4], 0, 255);
                        var hex = $"#{r:X2}{g:X2}{b:X2}";
                        if (isBg) bg = hex;
                        else fg = hex;
                        idx += 4;
                    }
                    break;
            }
        }
    }

    private static string Xterm256ToHex(int n)
    {
        if (n < 0) n = 0;
        if (n < 16) return Dimidium16[n];
        if (n <= 231)
        {
            var idx = n - 16;
            var r = idx / 36;
            var g = (idx % 36) / 6;
            var b = idx % 6;
            int Map(int c) => c == 0 ? 0 : 55 + (c * 40);
            return $"#{Map(r):X2}{Map(g):X2}{Map(b):X2}";
        }
        if (n <= 255)
        {
            var gray = 8 + ((n - 232) * 10);
            return $"#{gray:X2}{gray:X2}{gray:X2}";
        }
        return "#BAB7B6";
    }
}
