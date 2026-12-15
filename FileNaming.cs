using System;

namespace SharpMemories
{
    /// <summary>
    /// File name templates for screenshots and recordings.
    /// Tokens: {{game}} game name, {{date}} yyyyMMdd, {{time}} HHmmss, {{datetime}} yyyyMMdd_HHmmss,
    /// {{ms}} milliseconds (keeps rapid shots unique), {{original}} original name of an imported file.
    /// </summary>
    public static class FileNaming
    {
        public const string DefaultTemplate = "{{game}}_{{datetime}}_{{ms}}";

        public static string Build(string template, string game, DateTime time, string original = null)
        {
            if (string.IsNullOrWhiteSpace(template)) template = DefaultTemplate;

            string name = template
                .Replace("{{game}}", FileHelpers.MakeSafeFilename(game ?? "game"))
                .Replace("{{datetime}}", time.ToString("yyyyMMdd_HHmmss"))
                .Replace("{{date}}", time.ToString("yyyyMMdd"))
                .Replace("{{time}}", time.ToString("HHmmss"))
                .Replace("{{ms}}", time.ToString("fff"))
                .Replace("{{original}}", FileHelpers.MakeSafeFilename(original ?? "file"));

            name = FileHelpers.MakeSafeFilename(name).Trim().Trim('.');
            return string.IsNullOrWhiteSpace(name) ? FileHelpers.MakeSafeFilename(game ?? "game") + "_" + time.ToString("yyyyMMdd_HHmmss_fff") : name;
        }
    }
}
