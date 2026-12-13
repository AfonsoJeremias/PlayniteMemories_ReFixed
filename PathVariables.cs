using Playnite.SDK;
using Playnite.SDK.Models;
using System;

namespace SharpMemories
{
    /// <summary>
    /// Expands variables in user-entered paths:
    ///  - Windows environment variables: %USERPROFILE%, %APPDATA%, %LOCALAPPDATA%, %OneDrive%, ...
    ///  - Playnite game variables (Playnite's own ExpandGameVariables): {InstallDir}, {InstallDirName},
    ///    {ImagePath}, {ImageNameNoExt}, {ImageName}, {PlayniteDir}, {Name}, {Platform}, {PluginId}, ...
    ///  - {PlayniteDir} and {ExtensionDir} also work when no game is running (settings page).
    /// </summary>
    public static class PathVariables
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        public static IPlayniteAPI Api { get; set; }
        public static Game CurrentGame { get; set; }

        public static string Expand(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return input;

            var result = input;
            try
            {
                result = Environment.ExpandEnvironmentVariables(result);

                if (Api != null)
                {
                    if (CurrentGame != null)
                    {
                        result = Api.ExpandGameVariables(CurrentGame, result);
                    }
                    else
                    {
                        result = result.Replace("{PlayniteDir}", Api.Paths.ApplicationPath);
                    }

                    result = result.Replace("{ExtensionDir}", GamepadInputManager.PluginDirectory ?? string.Empty);
                }
            }
            catch (Exception e)
            {
                logger.Warn($"Could not expand variables in '{input}': {e.Message}");
            }
            return result;
        }
    }
}
