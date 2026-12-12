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

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text;

namespace GroupMachine
{
    /// <summary>
    /// Writes the usage text and header, and shows the update notice.
    /// </summary>
    internal sealed class ConsoleOutput
    {
        /// <summary>
        /// Shows the usage text.
        /// If an error message is provided, it is displayed first. This method never returns: it always ends the
        /// program, with exit code 1 if there was an error message and 0 if not.
        /// </summary>
        /// <param name="errorMessage">The error to display, or an empty string to show the usage information only.</param>
        [DoesNotReturn]
        public static void ShowUsage(string errorMessage = "")
        {
            Console.WriteLine($"Usage: {Process.GetCurrentProcess().ProcessName} [options] -o <folder> <mode> <source> [<source> ...]\n" +
                              $"Groups photos and videos into albums (folders) based on time & location.\n");

            if (string.IsNullOrEmpty(errorMessage))
                Console.WriteLine($"This is version {VersionHelper.OutputVersion(Globals.ProgramVersion)}, copyright © 2025-{DateTime.Now.Year} Richard Lawrence.\n" +
                                    "Gallery icons created by Freepik - Flaticon (https://www.flaticon.com/free-icons/gallery)\n" +
                                    "https://github.com/mrsilver76/groupmachine\n");

            PrintOptionsWithDescriptions();

            Console.WriteLine($"Logs are stored in {Path.Combine(Globals.AppDataPath, "Logs")} (log files older than 14 days are deleted).");

            if (!string.IsNullOrEmpty(errorMessage))
            {
                Console.WriteLine();
                Console.WriteLine($"Error: {errorMessage}");
                Environment.Exit(1);
            }
            Environment.Exit(0);
        }

        /// <summary>
        /// Prints the options in groups, each with its description.
        /// </summary>
        private static void PrintOptionsWithDescriptions()
        {
            // Define sections and their options + descriptions
            Dictionary<string, (string Option, string Description)[]> sections = new()
            {
                ["Mandatory"] =
                [
                    ("<source>", "One or more source directories to scan for photos and videos. Use multiple directories to process more than one location."),
                    ("-o, --output <folder>", "Destination folder where generated albums will be created. The folder will be created if it does not already exist."),
                ],
                
                ["Mode (exactly one mandatory)"] =
                [
                    ("-m, --move", "Move files into the generated album folders."),
                    ("-c, --copy", "Copy files into the generated album folders."),
                    ("-l, --link", "Create hard or symbolic links into the generated album folders."),
                    ("-s, --simulate", "Run in test mode and output a report. No files will be moved, copied, or linked.")
                ],

                ["File selection"] =
                [
                    ("-r, --recursive", "Include files from subfolders when scanning input directories."),
                    ("-nv, --no-video", "Exclude video files from processing."),
                    ("-np, --no-photo", "Exclude photo files from processing."),
                    ("-df, --date-from <date>", "Only include files taken on or after this date. Supports ISO 8601 dates in the format 'yyyy-MM-dd' or 'yyyy-MM-dd HH:mm:ss'. Use \"last\" to continue from the previous run."),
                    ("-dt, --date-to <date>", "Only include files taken before this date. Supports ISO 8601 dates in the format 'yyyy-MM-dd' or 'yyyy-MM-dd HH:mm:ss'. Use \"last\" to continue from the previous run."),
                    ("-xr, --exclude-recent", "Exclude files where the date taken is within the configured time threshold from the current date.")
                ],

                ["Grouping logic"] =
                [
                    ("-d, --distance <km>", "Maximum distance between files before starting a new album. Default is 10 km. Set to 0 to disable distance-based grouping."),
                    ("-t, --time <hours>", "Maximum time between files before starting a new album. Default is 48 hours. Set to 0 to disable time-based grouping.")
                ],

                ["Album naming"] =
                [
                    ("-g, --geocode <file>", "Use the supplied GeoNames data file to generate location-based album names. If unavailable, albums will use dates only."),
                    ("-f, --format <format>", "Date format used in album names. Default is \"dd MMM yyyy\". Example: \"yyyy-MM-dd\" produces names such as \"2025-07-15\"."),
                    ("-p, --precision <num>", "Location name precision from 1 to 3. Default is 3. 1 uses broad locations such as towns, cities, and districts. 2 includes villages and local areas. 3 includes precise spot features such as landmarks."),
                    ("-a, --append", "Append the specified date format to geolocated album names. Example: \"MMMM yyyy\" appends \"July 2025\"."),
                    ("-nr, --no-range", "Disable date ranges in album names. Albums will use only the first item's date instead of showing a start and end date."),
                    ("-npa, --no-part", "Disable part numbers. Multiple groups created on the same day will remain in a single album name rather than adding part suffixes."),
                    ("-pa, --prefix-album <text>", "Add a prefix to album folder names. Use / to create subfolders and placeholders such as <yyyy>, <MM>, and <dd> for date values."),
                    ("-u, --unique", "Ensure album folder names do not match existing folders by adding a numeric suffix such as (1), (2), and so on."),
                    ("-nd, --no-duplicate", "Do not remove files that are identical to another file in the same album. Files are compared by content, so duplicates with different names are also found.")
                ],

                ["Miscellaneous"] =
                [
                    ("-nc, --no-check", "Do not check GitHub for newer versions of GroupMachine."),
                    ("-ha, --hash-algo <type>", "Hash algorithm used for duplicate file detection. Options are crc, md5, and sha. Default is crc."),
                    ("-mp, --max-parallel <num>", $"Maximum number of parallel copy, move, or link operations. Default is {Globals.DefaultMaxParallel}. Lower it if a slow destination has problems."),
                    ("/?, -h, --help", "Display this help message and exit.")
                ]
            };

            // Determine max line width (at least 50 chars, or console width - 5). The console
            // width is unavailable when output is redirected, so assume 80 columns.
            int consoleWidth = 80;
            if (!Console.IsOutputRedirected)
                consoleWidth = Console.WindowWidth;
            int maxLineWidth = Math.Max(consoleWidth, 50) - 5;

            // Find max option length across all sections for consistent column width
            int firstColWidth = 0;
            foreach (var section in sections.Values)
                foreach (var (option, _) in section)
                    firstColWidth = Math.Max(firstColWidth, option.Length);
            firstColWidth += 2;  // 2-character gap

            // Print each section followed by the options
            foreach (var (header, options) in sections)
            {
                // Section header
                Console.WriteLine(header + ":");

                // Each option + description
                foreach (var (option, description) in options)
                {
                    // Wrap description
                    var wrapped = WrapText(description, maxLineWidth - firstColWidth - 1);  // -1 for extra indent
                    bool firstLine = true;

                    foreach (var line in wrapped)
                    {
                        if (firstLine)
                        {
                            // first line: 1-char indent + option + description
                            Console.WriteLine(" " + option.PadRight(firstColWidth) + line);
                            firstLine = false;
                        }
                        else
                        {
                            // wrapped lines: 1-char indent + firstColWidth spaces + 1 space + text
                            Console.WriteLine(new string(' ', firstColWidth + 2) + line);
                        }
                    }
                }

                Console.WriteLine();  // single newline between sections
            }

        }

        /// <summary>
        /// Wraps text at word boundaries into lines of at most maxWidth characters.
        /// </summary>
        /// <param name="text">The text to wrap.</param>
        /// <param name="maxWidth">The most characters allowed on a line.</param>
        /// <returns>The lines of text, each no longer than maxWidth unless a single word is longer.</returns>
        private static IEnumerable<string> WrapText(string text, int maxWidth)
        {
            var words = text.Split(' ');
            var line = new StringBuilder();

            foreach (var word in words)
            {
                int separatorWidth = 0;
                if (line.Length > 0)
                    separatorWidth = 1;   // A space is needed between the existing text and the new word

                // Does the word fit on the current line?
                bool wordFits = line.Length + separatorWidth + word.Length <= maxWidth;

                if (!wordFits)
                {
                    yield return line.ToString();
                    line.Clear();
                }

                if (line.Length > 0)
                    line.Append(' ');
                line.Append(word);
            }

            if (line.Length > 0)
                yield return line.ToString();
        }


        /// <summary>
        /// Shows the program version and copyright, then the folders, modes and filters in use.
        /// </summary>
        public static void ShowHeader()
        {
            string line = new('─', 70);

            Console.WriteLine(line);
            Console.WriteLine($"GroupMachine {VersionHelper.OutputVersion(Globals.ProgramVersion)}");
            Console.WriteLine($"Copyright © 2025-{DateTime.Now.Year} Richard Lawrence");
            Console.WriteLine("https://github.com/mrsilver76/groupmachine");
            Console.WriteLine();

            List<(string Title, string Value)> items = [];

            // Source folders
            if (Globals.SourceFolders.Count == 1)
                items.Add(("Source", Globals.SourceFolders[0]));
            else if (Globals.SourceFolders.Count > 1)
            {
                items.Add(("Sources", Globals.SourceFolders[0]));
                foreach (var folder in Globals.SourceFolders.Skip(1))
                    items.Add(("", folder));
            }

            // Destination
            items.Add(("Destination", Globals.DestinationFolder));

            // Grouping mode
            bool timeEnabled = Globals.TimeThreshold > 0;
            bool distEnabled = Globals.DistanceThreshold > 0;

            string grouping = "";

            if (timeEnabled && distEnabled)
                grouping = $"Time ({Globals.TimeThreshold:0.##} hr) or distance ({Globals.DistanceThreshold:0.##} km / {Globals.DistanceThreshold * 0.621371:F2} mi)";
            else if (timeEnabled)
                grouping = $"Time ({Globals.TimeThreshold:0.##} hr)";
            else if (distEnabled)
                grouping = $"Distance ({Globals.DistanceThreshold:0.##} km / {Globals.DistanceThreshold * 0.621371:F2} mi)";

            if (!string.IsNullOrEmpty(grouping))
                items.Add(("Grouping", grouping));

            // Operation mode
            string mode = Globals.CurrentOperationMode switch
            {
                Globals.OperationMode.Copy => "Copy",
                Globals.OperationMode.Move => "Move",
                Globals.OperationMode.HardSoftLink => "Link",
                Globals.OperationMode.Simulation => "Simulation",
                _ => "Unknown"
            };

            items.Add(("Operation mode", mode));

            // Optional date filter
            if (Globals.DateTakenFrom.HasValue && Globals.DateTakenTo.HasValue)
                items.Add(("Date filter", $"{Globals.DateTakenFrom.Value:dd MMM yyyy HH:mm:ss} to {Globals.DateTakenTo.Value:dd MMM yyyy HH:mm:ss}"));
            else if (Globals.DateTakenFrom.HasValue)
                items.Add(("Date filter", $"After {Globals.DateTakenFrom.Value:dd MMM yyyy HH:mm:ss}"));
            else if (Globals.DateTakenTo.HasValue)
                items.Add(("Date filter", $"Before {Globals.DateTakenTo.Value:dd MMM yyyy HH:mm:ss}"));

            // Now output the items in a nicely formatted way

            int pad = items.Max(i => i.Title.Length) + 4;

            foreach (var (title, value) in items)
                Console.WriteLine($"{title.PadRight(pad)}{value}");

            Console.WriteLine(line);
            Console.WriteLine();

            LogEnvironmentInfo();

            if (DateHelper.IsAmbiguousDateFormat(Globals.DateFormat))
                Logger.Write($"Warning: The date format '{Globals.DateFormat}' may be too minimal or ambiguous for album names.");
        }

        /// <summary>
        /// Writes the program version, .NET version, OS, architecture and command line to the log.
        /// </summary>
        private static void LogEnvironmentInfo()
        {
            string dotnet = RuntimeInformation.FrameworkDescription;
            string os = RuntimeInformation.OSDescription.Trim();

            string archName = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();

            Logger.Write($"Running {VersionHelper.OutputVersion(Globals.ProgramVersion)} on {dotnet} ({os}, {archName})", true);

            Logger.Write($"Command line: {Environment.CommandLine}", true);
        }

        /// <summary>
        /// Tells the user when a newer release is on GitHub.
        /// </summary>
        public static void CheckLatestRelease()
        {
            // Skip if disabled
            if (!Globals.GitHubVersionCheck)
                return;

            const string GitRepo = "mrsilver76/groupmachine";

            GitHubVersionChecker.VersionCheckResult result;
            try
            {
                result = GitHubVersionChecker.CheckLatestRelease(Globals.ProgramVersion, GitRepo, Path.Combine(Globals.AppDataPath, "versionCheck.ini"));

                if (!result.UpdateAvailable)
                    return;
            }
            catch (Exception ex)
            {
                // A problem here (e.g. a damaged versionCheck.ini) must not crash everything
                Logger.Write($"Version check failed: {ex.Message}", true);
                return;
            }

            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"  ℹ️ A new version ({VersionHelper.OutputVersion(result.LatestVersion)}) is available!");
            Console.ResetColor();
            Console.WriteLine($" You are using {VersionHelper.OutputVersion(Globals.ProgramVersion)}");
            Console.WriteLine($"     Get it from https://www.github.com/{GitRepo}/");
        }
    }
}
