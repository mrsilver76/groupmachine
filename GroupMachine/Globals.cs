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

using IniParser;
using IniParser.Model;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;

namespace GroupMachine
{
    /// <summary>
    /// Settings and shared state used by every stage of the pipeline: the user's options, the defaults,
    /// the list of media files and the paths used for logging and saved settings.
    /// </summary>
    internal sealed class Globals
    {
        /// <summary>
        /// Metadata describing a photo or video file.
        /// </summary>
        internal sealed class ImageMetadata
        {
            /// <summary>Full path to the media file.</summary>
            public required string FileName { get; set; }

            /// <summary>Size of the media file in bytes (0 if it could not be read), used for progress reporting.</summary>
            public long FileSize { get; set; }

            /// <summary>Date and time the media was created (taken or recorded).</summary>
            public DateTime DateCreated { get; set; }

            /// <summary>Latitude of the location where the media was captured (if available).</summary>
            public double Latitude { get; set; }

            /// <summary>Longitude of the location where the media was captured (if available).</summary>
            public double Longitude { get; set; }

            /// <summary>Returns True if the media has a location.</summary>
            public bool HasLocation
            {
                get
                {
                    // Technically (0,0) is in the Gulf of Guinea, but I'm pretty confident that no-one
                    // is going to be taking photos or videos there.
                    if (Latitude == 0 && Longitude == 0)
                        return false;
                    else
                        return true;
                }
            }

            /// <summary>Unique identifier for the album this media belongs to.</summary>
            public int AlbumID { get; set; }

            /// <summary>Name of the album (folder) this media belongs to.</summary>
            public string AlbumName { get; set; } = string.Empty;

            /// <summary>Part number of the album, used when splitting albums into multiple groups.</summary>
            public int Part { get; set; }

            /// <summary>Human-readable location name (via GeoNames lookup if available).</summary>
            public string? LocationName { get; set; }

            /// <summary>SHA hash of the whole file. Only worked out for files that share an album and size with another file, otherwise null.</summary>
            public byte[]? HashSHA { get; set; }

            /// <summary>True if this file is identical to another file in the same album, so it is dropped from the list.</summary>
            public bool IsDuplicate { get; set; }
        }

        /// <summary>
        /// How files reach the destination folder.
        /// </summary>
        internal enum OperationMode
        {
            /// <summary>Default value, should not be used.</summary>
            Unknown,

            /// <summary>Move files to the destination folder.</summary>
            Move,

            /// <summary>Copy files to the destination folder.</summary>
            Copy,

            /// <summary>Create hard or soft links in the destination folder.</summary>
            HardSoftLink,

            /// <summary>Create a simulation report without making any changes to files or folders.</summary>
            Simulation,
        }

        /// <summary>
        /// The hashing algorithm used to detect duplicates.
        /// </summary>
        internal enum HashMode
        {
            /// <summary>CRC64: the fastest, but the least reliable.</summary>
            CRC,
            /// <summary>MD5: slower than CRC64 and more reliable.</summary>
            MD5,
            /// <summary>SHA-256, or SHA-512 on 64-bit platforms: the slowest and the most reliable.</summary>
            SHA
        }

        #region User defined settings
        /// <summary>List of source folders to scan for media.</summary>
        public static List<string> SourceFolders { get; set; } = [];

        /// <summary>Destination folder for processed media.</summary>
        public static string DestinationFolder { get; set; } = "";

        /// <summary>Current file operation mode.</summary>
        public static OperationMode CurrentOperationMode { get; set; } = OperationMode.Unknown;

        /// <summary>Maximum distance in km for grouping media into the same album.</summary>
        public static double DistanceThreshold { get; set; } = 10.0;

        /// <summary>Maximum time in hours for grouping media into the same album.</summary>
        public static double TimeThreshold { get; set; } = 48.0;

        /// <summary>If true, scans subfolders of each source folder.</summary>
        public static bool ScanRecursive { get; set; }

        /// <summary>Date format used when naming albums.</summary>
        public static string DateFormat { get; set; } = "dd MMM yyyy";

        /// <summary>Path to the GeoNames database.</summary>
        public static string GeonamesDatabase { get; set; } = "";

        /// <summary>Additional formatting string appended to album names.</summary>
        public static string AppendFormat { get; set; } = "";

        /// <summary>If true, excludes videos from processing.</summary>
        public static bool NoVideos { get; set; } 

        /// <summary>If true, excludes photos from processing.</summary>
        public static bool NoPhotos { get; set; }

        /// <summary>If true, uses date ranges when naming albums.</summary>
        public static bool UseDateRange { get; set; } = true;

        /// <summary>If true, appends part numbers for albums with the same name.</summary>
        public static bool UsePartNumbers { get; set; } = true;

        /// <summary>Level of precision (1-3) for album names. 1 is broad, 3 is explicit.</summary>
        public static int LocationPrecision { get; set; } = 3;

        /// <summary>Include only media taken on or after this date.</summary>
        public static DateTime? DateTakenFrom { get; set; }

        /// <summary>Include only media taken before this date.</summary>
        public static DateTime? DateTakenTo { get; set; }

        /// <summary>If true, excludes recently taken files from processing.</summary>
        public static bool ExcludeRecent { get; set; }

        /// <summary>Prefix for album folder names, can include date tokens.</summary>
        public static string AlbumPrefix { get; set; } = "";

        /// <summary>If true, checks for any later version on GitHub</summary>
        public static bool GitHubVersionCheck { get; set; } = true;

        /// <summary>If true, albums will not be assigned a name that conflicts with a folder that already exists</summary>
        public static bool AvoidExistingFolders { get; set; }

        /// <summary>Number of parallel copy, move or link tasks used when -mp is not given.</summary>
        public const int DefaultMaxParallel = 4;

        /// <summary> Maximum number of parallel tasks to use when processing files. Anything less than 1 is set to
        /// 1 (single-threaded). Default of -2 means -mp was not given, so DefaultMaxParallel is used.</summary>
        public static int MaxParallel { get; set; } = -2;

        /// <summary>Type of hashing algorithm to use for duplicate detection.</summary>
        public static HashMode DuplicateCheckMode { get; set; } = HashMode.CRC;

        /// <summary>If true, files that are identical to another file in the same album are kept instead of being removed.</summary>
        public static bool NoDuplicateCheck { get; set; }

        #endregion

        #region Internal settings
        /// <summary>List containing metadata for all scanned media files.</summary>
        public static List<ImageMetadata> ImageMetadataList { get; set; } = [];

        /// <summary>Version of the running application.</summary>
        public static Version ProgramVersion { get; set; } = Assembly.GetExecutingAssembly().GetName().Version!;

        /// <summary>Path to the application data folder.</summary>
        public static string AppDataPath { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "GroupMachine");
        
        /// <summary>GeoNames lookup instance for resolving location names.</summary>
        public static GeoNamesLookup? GeoNamesLookup { get; set; }

        /// <summary>Locks to prevent multiple threads writing to the same destination path simultaneously.</summary>
        public static readonly ConcurrentDictionary<string, object> PathLocks = new();

        /// <summary>Total bytes of all discovered media files (before the date filter), used for progress reporting during the metadata scan.</summary>
        public static long TotalFileBytesToProcess { get; set; }

        /// <summary>
        /// Readable label of the media type being processed (photos, videos, or both).
        /// </summary>
        public static string MediaLabel
        {
            get
            {
                if (!NoPhotos && !NoVideos) return "photos and videos";
                if (!NoPhotos) return "photos";
                if (!NoVideos) return "videos";
                Logger.Write("Eek! Both NoPhotos and NoVideos are true.", true);
                return "unknown media";
            }
        }

        /// <summary>
        /// Readable description of the current operation mode.
        /// </summary>
        public static string CopyModeText
        {
            get
            {
                return CurrentOperationMode switch
                {
                    OperationMode.Move => "Moving",
                    OperationMode.Copy => "Copying",
                    OperationMode.HardSoftLink => "Linking",
                    OperationMode.Simulation => "Simulating",
                    _ => "Unknown"
                };
            }
        }

        /// <summary>Timestamp of the last processed media file.</summary>
        public static DateTime? LastProcessedTimestamp { get; set; }
        #endregion

        /// <summary>
        /// Loads the last processed timestamp from the settings INI file, if it exists and is valid.
        /// </summary>
        public static void GetLastProcessedTimestamp()
        {
            string iniFile = Path.Combine(Globals.AppDataPath, "settings.ini");
            if (!File.Exists(iniFile))
            {
                Globals.LastProcessedTimestamp = null;
                return;
            }

            var parser = new FileIniDataParser();
            IniData data = parser.ReadFile(iniFile);

            string value = data["LastProcessed"]["Timestamp"];

            if (!string.IsNullOrWhiteSpace(value) && DateHelper.TryParseIso8601(value, out var parsed))
            {
                Logger.Write($"Found last processed timestamp in {iniFile}: {parsed}", true);
                Globals.LastProcessedTimestamp = parsed;
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(value))
                    Logger.Write($"Warning: Invalid timestamp format in {iniFile}: {value}");

                Globals.LastProcessedTimestamp = null;
            }
        }

        /// <summary>
        /// Saves the last processed timestamp to the settings INI file in ISO 8601 format.
        /// </summary>
        /// <param name="timestamp">The creation date of the newest file processed.</param>
        public static void SaveLastProcessedTimestamp(DateTime timestamp)
        {
            string iniFile = Path.Combine(Globals.AppDataPath, "settings.ini");
            var parser = new FileIniDataParser();

            IniData data = new();
            if (File.Exists(iniFile))
                data = parser.ReadFile(iniFile);

            // Always save in unambiguous ISO format
            data["LastProcessed"]["Timestamp"] = timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

            parser.WriteFile(iniFile, data);
            Logger.Write($"Saved last processed timestamp to {iniFile}: {timestamp}", true);
            Globals.LastProcessedTimestamp = timestamp;
        }
    }
}
