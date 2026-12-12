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

namespace GroupMachine
{
    /// <summary>
    /// Parses and validates the command line arguments.
    /// </summary>
    internal sealed class CommandLineParser
    {
        /// <summary>Command line options that must be followed by a value</summary>
        private static readonly HashSet<string> OptionsWithValue =
        [
            "-p", "--precision",
            "-d", "--distance",
            "-t", "--time",
            "-f", "--format",
            "-a", "--append",
            "-g", "--geocode", "--geonames",
            "-o", "--output",
            "-df", "--date-from",
            "-dt", "--date-to",
            "-pa", "--prefix-album",
            "-mp", "--max-parallel",
            "-ha", "--hash", "--hash-algo", "--hash-algorithm"
        ];

        /// <summary>
        /// Parses the command line arguments into the settings on Globals, validates them and works out how
        /// many files to process in parallel. Shows the usage message and exits if anything is wrong.
        /// </summary>
        /// <param name="args">The command-line arguments.</param>
        public static void ParseArguments(string[] args)
        {
            if (args.Length == 0)
                ConsoleOutput.ShowUsage();

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i].ToLower(CultureInfo.InvariantCulture);

                // Every option that takes a value must have one following it

                if (OptionsWithValue.Contains(arg) && i + 1 >= args.Length)
                    ConsoleOutput.ShowUsage($"Option '{arg}' requires a value.");

                if (arg == "-m" || arg == "--move")
                    SetOperationMode(Globals.OperationMode.Move);
                else if (arg == "-c" || arg == "--copy")
                    SetOperationMode(Globals.OperationMode.Copy);
                else if (arg == "-l" || arg == "--link")
                    SetOperationMode(Globals.OperationMode.HardSoftLink);
                else if (arg == "-s" || arg == "--simulate" || arg == "--simulation")
                    SetOperationMode(Globals.OperationMode.Simulation);
                else if (arg == "-p" || arg == "--precision")
                {
                    if (int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int precision) && precision >= 1 && precision <= 3)
                    {
                        Globals.LocationPrecision = precision;
                        i++;  // Skip next argument as it's the value
                    }
                    else
                        ConsoleOutput.ShowUsage("Invalid value for location precision (must be 1,2 or 3)");
                }
                else if (arg == "-r" || arg == "--recursive")
                    Globals.ScanRecursive = true;
                else if (arg == "-nr" || arg == "--no-range")
                    Globals.UseDateRange = false;
                else if (arg == "-npa" || arg == "--no-part" || arg == "--no-parts")
                    Globals.UsePartNumbers = false;
                else if (arg == "-d" || arg == "--distance")
                {
                    if (double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double distance))
                    {
                        Globals.DistanceThreshold = distance;
                        i++;  // Skip next argument as it's the value
                    }
                    else
                        ConsoleOutput.ShowUsage("Invalid value for distance.");
                }
                else if (arg == "-t" || arg == "--time")
                {
                    if (double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double time))
                    {
                        Globals.TimeThreshold = time;
                        i++;  // Skip next argument as it's the value
                    }
                    else
                        ConsoleOutput.ShowUsage("Invalid value for time.");
                }
                else if (arg == "-f" || arg == "--format")
                {
                    if (!DateHelper.IsValidDateFormat(args[i + 1]))
                        ConsoleOutput.ShowUsage($"Invalid date format '{args[i + 1]}'");
                    DateHelper.ValidateExpandedFormat(args[i + 1], "-f", true);
                    Globals.DateFormat = args[i + 1];
                    i++;  // Skip next argument
                }
                else if (arg == "-a" || arg == "--append")
                {
                    if (!DateHelper.IsValidDateFormat(args[i + 1]))
                        ConsoleOutput.ShowUsage($"Invalid date format '{args[i + 1]}'");
                    DateHelper.ValidateExpandedFormat(args[i + 1], "-a", false);
                    Globals.AppendFormat = args[i + 1];
                    i++;  // Skip next argument
                }
                else if (arg == "-h" || arg == "--help" || arg == "/?")
                    ConsoleOutput.ShowUsage();
                else if (arg == "-g" || arg == "--geocode" || arg == "--geonames")
                {
                    Globals.GeonamesDatabase = args[i + 1];
                    i++;  // Skip next argument
                }
                else if (arg == "-o" || arg == "--output")
                {
                    Globals.DestinationFolder = args[i + 1];
                    i++;  // Skip next argument
                }
                else if (arg == "-nv" || arg == "--no-video" || arg == "--no-videos")
                    Globals.NoVideos = true;
                else if (arg == "-np" || arg == "--no-photo" || arg == "--no-photos")
                    Globals.NoPhotos = true;
                else if (arg == "-xr" || arg == "--exclude-recent")
                    Globals.ExcludeRecent = true;
                else if (arg == "-df" || arg == "--date-from")
                {
                    if (DateHelper.TryParseDateArg(args[i + 1], out var parsedDate))
                        Globals.DateTakenFrom = parsedDate;
                    else
                        ConsoleOutput.ShowUsage($"Invalid date-from date format '{args[i + 1]}'.");
                    i++;  // Skip next argument
                }
                else if (arg == "-dt" || arg == "--date-to")
                {
                    if (DateHelper.TryParseDateArg(args[i + 1], out var parsedDate))
                        Globals.DateTakenTo = parsedDate;
                    else
                        ConsoleOutput.ShowUsage($"Invalid date-to date format '{args[i + 1]}'.");
                    i++;  // Skip next argument
                }
                else if (arg == "-pa" || arg == "--prefix-album")
                {
                    Globals.AlbumPrefix = args[i + 1];
                    i++;  // Skip next argument
                }
                else if (arg == "-nc" || arg == "--no-check")
                    Globals.GitHubVersionCheck = false;
                else if (arg == "-u" || arg == "--unique")
                    Globals.AvoidExistingFolders = true;
                else if (arg == "-nd" || arg == "--no-duplicate" || arg == "--no-duplicates")
                    Globals.NoDuplicateCheck = true;
                else if (arg == "-mp" || arg == "--max-parallel")
                {
                    if (int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int procs))
                    {
                        Globals.MaxParallel = procs;
                        i++;  // Skip next argument
                    }
                    else
                        ConsoleOutput.ShowUsage($"Invalid value for max parallel tasks '{args[i + 1]}'.");
                }
                else if (arg == "-ha" || arg == "--hash" || arg == "--hash-algo" || arg == "--hash-algorithm")
                {
                    Globals.DuplicateCheckMode = Hashing.TryParseHashMode(args[i+1]);
                    i++;  // Skip next argument
                }
                else if (arg.StartsWith('-'))
                    ConsoleOutput.ShowUsage($"Unrecognised option '{arg}'.");

                // All other options have been exhausted, so this must be a source folder

                else if (Directory.Exists(args[i]))
                    Globals.SourceFolders.Add(args[i]);
                else
                    ConsoleOutput.ShowUsage($"Unrecognised argument '{args[i]}'.");
            }

            // Validate the arguments
            Validate();

            // Creates the destination folder if it doesn't exist
            CreateDestinationFolder();
        }

        /// <summary>
        /// Records the operation mode. Shows the usage message and exits if a different mode was already chosen.
        /// </summary>
        /// <param name="operationMode">The mode chosen by the option just read.</param>
        private static void SetOperationMode(Globals.OperationMode operationMode)
        {
            // If something is set and it's not the same thing again, then it's a conflict
            if (Globals.CurrentOperationMode != Globals.OperationMode.Unknown && Globals.CurrentOperationMode != operationMode)
                ConsoleOutput.ShowUsage("Conflicting operation modes specified. Please choose only one of: -c, -m, -l or -s.");
 
            // All good, set the mode
            Globals.CurrentOperationMode = operationMode;
        }

        /// <summary>
        /// Returns the full path with any trailing directory separator removed, so that different
        /// spellings of the same folder (relative, trailing slash) compare equal. The path need not exist.
        /// </summary>
        /// <param name="path">The path to normalise.</param>
        /// <returns>The full path without a trailing directory separator.</returns>
        internal static string NormalisePath(string path)
        {
            string full = Path.GetFullPath(path);
            string root = Path.GetPathRoot(full) ?? "";

            // The drive is root if the full path is the same length or shorter than the root.
            bool isDriveRoot = full.Length <= root.Length;   // "C:\" or "/" must keep their trailing separator
            if (isDriveRoot)
                return full;

            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        /// <summary>
        /// True if two paths refer to the same folder. Case is ignored on Windows and macOS,
        /// whose default file systems are case-insensitive, and respected on Linux.
        /// </summary>
        /// <param name="a">The first path.</param>
        /// <param name="b">The second path.</param>
        /// <returns>True if both paths refer to the same folder.</returns>
        internal static bool IsSamePath(string a, string b)
        {
            // Does this OS ignore case in file paths?
            bool caseInsensitiveFileSystem = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

            StringComparison comparison = StringComparison.Ordinal;
            if (caseInsensitiveFileSystem)  // It does, so ignore case
                comparison = StringComparison.OrdinalIgnoreCase;

            // Normalise both and then compare
            string normalisedA = NormalisePath(a);
            string normalisedB = NormalisePath(b);
            return string.Equals(normalisedA, normalisedB, comparison);
        }

        /// <summary>
        /// Validates the parsed command line arguments and shows usage information if any are invalid.
        /// </summary>
        private static void Validate()
        {
            // Check if both photos and videos are excluded

            if (Globals.NoPhotos && Globals.NoVideos)
                ConsoleOutput.ShowUsage("Both photos and videos have been excluded. Nothing to do.");

            // Check that at least one source folder is specified

            if (Globals.SourceFolders.Count == 0)
                ConsoleOutput.ShowUsage("No source folders specified. Please provide at least one source folder.");

            // Check that a destination folder is specified. It doesn't have to exist, since
            // it'll be created if it doesn't later on.

            if (string.IsNullOrEmpty(Globals.DestinationFolder))
                ConsoleOutput.ShowUsage("No destination folder specified. Please use -o to provide one.");

            // Check that an operation mode is specified

            if (Globals.CurrentOperationMode == Globals.OperationMode.Unknown)
                ConsoleOutput.ShowUsage("An operation mode is required. Please use one of: -m, -c, -l or -s.");

            // Check that every source folder exists and is not the same as the destination folder

            foreach (var folder in Globals.SourceFolders)
            {
                if (!Directory.Exists(folder))
                    ConsoleOutput.ShowUsage($"Source folder '{folder}' does not exist.");
                if (IsSamePath(folder, Globals.DestinationFolder))
                    ConsoleOutput.ShowUsage($"Source folder '{folder}' cannot be the same as the destination folder.");
            }

            // Check that the time and distance thresholds are valid

            if (Globals.TimeThreshold < 0)
                ConsoleOutput.ShowUsage("Time threshold cannot be a negative number.");

            if (Globals.DistanceThreshold < 0)
                ConsoleOutput.ShowUsage("Distance threshold cannot be a negative number.");

            if (Globals.TimeThreshold == 0 && Globals.DistanceThreshold == 0)
                ConsoleOutput.ShowUsage("At least one of the time or distance thresholds must be greater than zero.");

            // Check that the GeoNames database file exists if specified

            if (!string.IsNullOrEmpty(Globals.GeonamesDatabase) && !File.Exists(Globals.GeonamesDatabase))
                ConsoleOutput.ShowUsage($"GeoNames data file '{Globals.GeonamesDatabase}' does not exist.");

            // If the user has specified an append format, they must also specify a GeoNames database

            if (string.IsNullOrEmpty(Globals.GeonamesDatabase) && !string.IsNullOrEmpty(Globals.AppendFormat))
                ConsoleOutput.ShowUsage("Cannot append date format to album names without GeoNames data file.");

            // If the user has specified a date range, ensure the 'from' date is before the 'to' date

            if (Globals.DateTakenFrom != null && Globals.DateTakenTo != null &&
                Globals.DateTakenFrom >= Globals.DateTakenTo)
                ConsoleOutput.ShowUsage("The date-from date cannot be later or the same as the date-to date.");

            // If the user has specified a date range, ensure the 'from' date is not in the future

            if (Globals.DateTakenFrom != null && Globals.DateTakenFrom > DateTime.Now)
                ConsoleOutput.ShowUsage("The date-from date cannot be in the future.");

            // If the user has specified an album prefix, ensure it is valid
            if (!string.IsNullOrEmpty(Globals.AlbumPrefix))
                DateHelper.ValidateTemplate(Globals.AlbumPrefix, DateTime.Now);

            // The user gave no value, so pick a default.
            if (Globals.MaxParallel == -2)
            {
                Globals.MaxParallel = Globals.DefaultMaxParallel;
                Logger.Write($"Using the default of {Globals.MaxParallel} parallel tasks.", true);
            }
            else if (Globals.MaxParallel < 1)
            {
                Logger.Write("Invalid value for max parallel tasks. Using 1 (single-threaded).", true);
                Globals.MaxParallel = 1;
            }
            else
            {
                Logger.Write($"Using user-specified {Globals.MaxParallel} parallel tasks.", true);
            }

            // If the user has asked to exclude recently created files, then we need to adjust
            // the date range accordingly. If no date range is specified, we set the 'to' date
            // to the recent threshold. If a date range is specified, we adjust the 'to' date
            // if it is after the recent threshold.

            if (Globals.ExcludeRecent)
            {
                DateTime recentThreshold = DateTime.Now.AddHours(-Globals.TimeThreshold);
                if (Globals.DateTakenTo == null || Globals.DateTakenTo > recentThreshold)
                {
                    Globals.DateTakenTo = recentThreshold;
                    Logger.Write($"Excluding files taken after {recentThreshold:dd MMM yyyy HH:mm:ss} due to --exclude-recent", true);
                }
            }
        }

        // Some functions which aren't technically command line parsing, but are used by
        // this class to prepare for processing.

        /// <summary>
        /// Creates the destination folder if it doesn't exist. Does nothing in simulation mode.
        /// </summary>
        private static void CreateDestinationFolder()
        {
            // Don't create the folder if we're simulating
            if (Globals.CurrentOperationMode == Globals.OperationMode.Simulation)
                return;

            if (Directory.Exists(Globals.DestinationFolder))
                return;

            Logger.Write($"Destination folder '{Globals.DestinationFolder}' does not exist. Creating it.", true);

            try
            {
                Directory.CreateDirectory(Globals.DestinationFolder);
            }
            catch (Exception ex)
            {
                ConsoleOutput.ShowUsage($"Could not create destination folder '{Globals.DestinationFolder}': {ex.Message}");
            }
        }

    }
}
