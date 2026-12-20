using System.Reflection;

namespace MyLittleRangeBook
{
    public static class AssemblyExtensions
    {
        /// <summary>
        ///     Reads a text file that is an embedded resource in an assembly.
        /// </summary>
        /// <param name="assembly"></param>
        /// <param name="fullResourceName"></param>
        /// <returns></returns>
        /// <exception cref="FileNotFoundException"></exception>
        public static async Task<string> ReadEmbeddedTextFileAsync(this Assembly assembly, string fullResourceName)
        {
            await using Stream? stream = assembly.GetManifestResourceStream(fullResourceName);
            if (stream == null)
            {
                throw new FileNotFoundException($"Embedded resource '{fullResourceName}' not found.");
            }

            using StreamReader reader = new(stream);

            return await reader.ReadToEndAsync();
        }

        /// <summary>
        ///     Will retrieve the app info version from the executing assembly.
        /// </summary>
        /// <remarks>
        ///     Returns the complete informational version, including every SemVer build-metadata component.
        /// </remarks>
        /// <returns></returns>
        public static string GetAssemblyVersionInformation(this Assembly assembly)
        {
            string v = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                              ?.InformationalVersion ?? "Unknown";


            return PreserveInformationalVersion(v);
        }

        public static string PreserveInformationalVersion(string? v)
        {
            return v ?? string.Empty;
        }

        [Obsolete("Use PreserveInformationalVersion; SemVer build metadata is now preserved in full.")]
        public static string RemoveFullGitShaFromInformationalVersion(string? v) => PreserveInformationalVersion(v);
    }
}