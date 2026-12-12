/*
 * GroupMachine - Groups photos and videos into albums (folders) based on time & location changes.
 * Copyright (c) 2025 Richard Lawrence
 * http://github.com/mrsilver76/groupmachine/
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 2 of the License, or
 * (at your option) any later version.
 *  
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/

using System.Globalization;
using System.Text.RegularExpressions;

namespace GroupMachine
{
    /// <summary>
    /// Parses date arguments and applies album name templates.
    /// </summary>
    internal sealed partial class DateHelper
    {
        /// <summary>Characters that the operating system does not allow in a file or folder name.</summary>
        private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

        /// <summary>A list of reserved file names on Windows. We cannot use these as album names.</summary>
        private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
        {
         "CON", "PRN", "AUX", "NUL",
         "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
         "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };
        /// <summary>Characters that split a template or an expanded date format into folder levels.</summary>
        private static readonly char[] PathSeparators = GetPathSeparators();

        /// <summary>Returns the characters that separate folder levels on this operating system.</summary>
        private static char[] GetPathSeparators()
        {
            if (OperatingSystem.IsWindows())
                return ['/', '\\'];
            return ['/'];
        }

        /// <summary>
        /// Tries to parse a date string in ISO 8601 format.
        /// </summary>
        /// <param name="input">The text to parse, for example 2025-03-15 or 2025-03-15 14:30:00.</param>
        /// <param name="result">The parsed date and time, if the text was valid.</param>
        /// <returns>True if the text was a valid ISO 8601 date.</returns>
        public static bool TryParseIso8601(string input, out DateTime result)
        {
            string[] formats = [ "yyyy-MM-dd",
                                 "yyyy-MM-dd HH:mm",
                                 "yyyy-MM-dd HH:mm:ss",
                                 "yyyy-MM-ddTHH:mm",
                                 "yyyy-MM-ddTHH:mm:ss" ];

            return DateTime.TryParseExact(input, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out result);
        }

        /// <summary>
        /// Parses a command-line date argument, handling "last" and ISO 8601 dates.
        /// </summary>
        /// <param name="input">The string from args.</param>
        /// <param name="result">The parsed DateTime, or null.</param>
        /// <returns>True if input is valid ("last" or ISO date); false if invalid format.</returns>
        public static bool TryParseDateArg(string input, out DateTime? result)
        {
            if (string.Equals(input, "last", StringComparison.OrdinalIgnoreCase))
            {
                // Use the last processed timestamp if there is one
                result = Globals.LastProcessedTimestamp;
                return true;  // "last" is always considered valid even if timestamp is null
            }

            if (TryParseIso8601(input, out var parsed))
            {
                result = parsed;
                return true;
            }

            // Invalid format
            result = null;
            return false;
        }

        /// <summary>
        /// Returns whether the format can be applied to a date.
        /// </summary>
        /// <param name="format">The .NET date format to check.</param>
        /// <returns>True if the format is not empty and can be applied to a date.</returns>
        public static bool IsValidDateFormat(string format)
        {
            if (string.IsNullOrWhiteSpace(format))
                return false;

            try
            {
                _ = DateTime.Today.ToString(format, CultureInfo.CurrentCulture);
                return true;
            }
            catch (Exception)
            {
                // Any failure means it is not usable
                return false;
            }
        }

        /// <summary>
        /// Returns whether the format is too short to make a useful folder name.
        /// </summary>
        /// <param name="format">The .NET date format to check.</param>
        /// <returns>True if the format has three characters or fewer, or has fewer than two of day, month and year.</returns>
        public static bool IsAmbiguousDateFormat(string format)
        {
            // Strip quotes, whitespace
            string clean = format.Trim().ToLowerInvariant();

            // Heuristic: format is too short or lacks variety
            if (clean.Length <= 3)
                return true;

            // Check for presence of at least two distinct components (d, M, y)
            bool hasDay = clean.Contains('d');
            bool hasMonth = clean.Contains('m');
            bool hasYear = clean.Contains('y');

            int components = Convert.ToInt32(hasDay) + Convert.ToInt32(hasMonth) + Convert.ToInt32(hasYear);

            return components < 2;
        }

        /// <summary>
        /// Validates that the template is syntactically and semantically safe. Exits with a
        /// usage message if it is not.
        /// </summary>
        /// <param name="template">The album prefix template, for example "Trips/&lt;yyyy&gt;/".</param>
        /// <param name="sampleDate">A date used to expand the placeholders for the check.</param>
        public static void ValidateTemplate(string template, DateTime sampleDate)
        {
            if (string.IsNullOrWhiteSpace(template))
                ConsoleOutput.ShowUsage("Template cannot be empty.");

            // Split into segments using allowed separators
            var segments = SplitSegments(template);

            foreach (var segment in segments)
            {
                // Expand date placeholders
                string expanded = ExpandDatePlaceholders(segment, sampleDate);
                ValidateFolderSegment(segment, expanded);
            }
        }

        /// <summary>
        /// Validates that a date format (-f or -a) expands to a usable folder name.
        /// A / or \ in the result creates sub-folders, so each level is checked on its own.
        /// Exits with a usage message if it is not usable.
        /// </summary>
        /// <param name="format">The .NET date format.</param>
        /// <param name="option">The option name, for the error message (for example "-f").</param>
        /// <param name="allowSubFolders">False if the expansion must be a single folder level.</param>
        public static void ValidateExpandedFormat(string format, string option, bool allowSubFolders)
        {
            string expanded = DateTime.Today.ToString(format, CultureInfo.CurrentCulture);

            if (!allowSubFolders && expanded.IndexOfAny(PathSeparators) >= 0)
                ConsoleOutput.ShowUsage($"Date format '{format}' ({option}) expands to '{expanded}', which would create sub-folders. Use a format without '/' or '\\'.");

            foreach (var level in expanded.Split(PathSeparators, StringSplitOptions.None))
            {
                // Empty levels (for example a leading or doubled separator) are not usable folder names
                if (level.Length == 0)
                    ConsoleOutput.ShowUsage($"Date format '{format}' ({option}) expands to '{expanded}', which contains an empty folder name.");

                ValidateFolderSegment(format, level);
            }
        }

        /// <summary>
        /// Exits with a usage message if one expanded folder name is not usable.
        /// </summary>
        /// <param name="source">What the user typed that produced this name, for the message.</param>
        /// <param name="expanded">The folder name after date placeholders have been expanded.</param>
        private static void ValidateFolderSegment(string source, string expanded)
        {
            // ':' is only invalid on Windows, but reject it everywhere so a setup that
            // would fail on one platform is caught on all of them
            if (expanded.IndexOfAny(InvalidFileNameChars) >= 0 || expanded.Contains(':'))
                ConsoleOutput.ShowUsage($"'{source}' expands to '{expanded}' which contains characters that cannot be used in a folder name. To use a literal character, put it in single quotes (for example HH'h'mm).");

            // '.' and '..' would point at the current or parent folder
            if (expanded == "." || expanded == "..")
                ConsoleOutput.ShowUsage($"'{source}' expands to '{expanded}' which is not a valid folder name.");

            if (ReservedNames.Contains(expanded))
                ConsoleOutput.ShowUsage($"'{source}' expands to reserved name '{expanded}'.");
        }

        /// <summary>
        /// Applies the template to a folder name, producing a safe relative path.
        /// Assumes ValidateTemplate has already been called.
        /// </summary>
        /// <param name="template">The album prefix template, for example "Trips/&lt;yyyy&gt;/".</param>
        /// <param name="date">The date used to expand the placeholders.</param>
        /// <param name="folderName">The album name, added to the end of the last level of the template.</param>
        /// <returns>The relative path of the album folder.</returns>
        public static string ApplyTemplate(string template, DateTime date, string folderName)
        {
            // Split template into segments by folder separator
            var segments = template.Split(PathSeparators, StringSplitOptions.None)
                .Select(s => ExpandDatePlaceholders(s, date))
                .ToList();

            // Append the folder name to the last segment
            if (segments.Count == 0)
                segments.Add(folderName);
            else
                segments[^1] += folderName;

            // Combine into a proper path
            string output = Path.Combine([.. segments]);

            Logger.Write($"Applied '{template}' with {date:yyyy-MM-dd} and folder '{folderName}' -> '{output}'", true);
            return output;
        }

        /// <summary>
        /// Splits a template into folder levels.
        /// </summary>
        /// <param name="template">The template to split.</param>
        /// <returns>The non-empty levels of the template.</returns>
        private static List<string> SplitSegments(string template)
        {
            return [.. template.Split(PathSeparators, StringSplitOptions.None).Where(s => s.Length > 0)];
        }

        /// <summary>
        /// Expands any .NET date format placeholders (marked by &lt; and &gt;) in one level of a template.
        /// Exits with a usage message if a placeholder is not a valid date format.
        /// </summary>
        /// <param name="segment">One level of the template.</param>
        /// <param name="date">The date used to expand the placeholders.</param>
        /// <returns>The segment with each placeholder replaced by the formatted date.</returns>
        private static string ExpandDatePlaceholders(string segment, DateTime date)
        {
            return DatePlaceholder().Replace(segment, m =>
            {
                try
                {
                    return date.ToString(m.Groups[1].Value, CultureInfo.CurrentCulture);
                }
                catch (Exception ex)
                {
                    // This will cause the program to exit immediately which could be an
                    // issue if this occurs during processing rather than startup. However
                    // since we also check at startup, this should be rare.
                    ConsoleOutput.ShowUsage($"Invalid date format '{m.Groups[1].Value}': {ex}");
                    return string.Empty;  // Unreachable but satisfies compiler
                }
            });
        }

        /// <summary>Matches a date format placeholder such as &lt;yyyy&gt;, capturing the text between the brackets.</summary>
        [GeneratedRegex("<([^>]+)>")]
        private static partial Regex DatePlaceholder();
    }
}
