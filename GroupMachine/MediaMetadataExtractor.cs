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

using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.Formats.Xmp;
using System.Globalization;
using System.Text.RegularExpressions;

namespace GroupMachine
{
    /// <summary>
    /// Reads dates and locations from photos and videos, fills in missing locations and builds location-based
    /// album names. It falls back to the file's own dates when the metadata is incomplete or missing.
    /// </summary>
    internal sealed partial class MediaMetadataExtractor
    {
        /// <summary>A set of file extensions that will be examined and grouped</summary>
        private static readonly HashSet<string> PhotoExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".heic", ".heif", ".avif" };
        /// <summary>A set of video extensions that will be examined and grouped</summary>
        private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mov", ".m4v" };

        /// <summary>Dates before this are treated as not provided (a zero QuickTime date decodes to 1904-01-01)</summary>
        private static readonly DateTime EarliestPlausibleDate = new(1990, 1, 1);

        /// <summary>
        /// Returns whether a date read from metadata is believable. Anything before 1990 is treated
        /// the same as if the file had no date at all.
        /// </summary>
        /// <param name="dateTime">The date read from the metadata.</param>
        /// <returns>True if the date is 1 January 1990 or later.</returns>
        private static bool IsPlausibleDate(DateTime dateTime)
        {
            return dateTime >= EarliestPlausibleDate;
        }

        /// <summary>
        /// Reads the date the content was created from the file's metadata, falling back to the file's creation or
        /// last write time.
        /// </summary>
        /// <param name="directories">The metadata directories read from the file.</param>
        /// <param name="filePath">The path to the file, used for the fallback date.</param>
        /// <param name="metadata">The metadata object that DateCreated is stored on.</param>
        public static void ExtractDate(IReadOnlyList<MetadataExtractor.Directory> directories, string filePath, Globals.ImageMetadata metadata)
        {
            DateTime? dateTime = null;

            // Try EXIF metadata for photos

            var subIfd = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();
            if (subIfd != null)
            {
                // Check for DateTimeOriginal and DateTimeDigitized (both SubIFD tags), in that order
                int[] tags = [ExifDirectoryBase.TagDateTimeOriginal, ExifDirectoryBase.TagDateTimeDigitized];

                foreach (var tag in tags)
                {
                    if (subIfd.TryGetDateTime(tag, out DateTime exifDateTime) && IsPlausibleDate(exifDateTime))
                    {
                        dateTime = exifDateTime;
                        break;
                    }
                }
            }

            // DateTime is an IFD0 tag, used by edited or scanned files that have no original/digitized date

            if (!dateTime.HasValue)
            {
                var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();
                if (ifd0?.TryGetDateTime(ExifDirectoryBase.TagDateTime, out DateTime ifd0DateTime) == true && IsPlausibleDate(ifd0DateTime))
                    dateTime = ifd0DateTime;
            }

            // Try QuickTime metadata for videos, specifically TagCreationDate

            if (!dateTime.HasValue)
            {
                var qtMeta = directories.OfType<QuickTimeMetadataHeaderDirectory>().FirstOrDefault();
                if (qtMeta?.TryGetDateTimeOffset(QuickTimeMetadataHeaderDirectory.TagCreationDate, out DateTimeOffset qtOffsetDate) == true)
                {
                    // Use the clock time where the video was shot, which is what photos record
                    if (IsPlausibleDate(qtOffsetDate.DateTime))
                        dateTime = qtOffsetDate.DateTime;
                }
                else if (qtMeta?.TryGetDateTime(QuickTimeMetadataHeaderDirectory.TagCreationDate, out DateTime qtCreationDate) == true && IsPlausibleDate(qtCreationDate))
                {
                    // A date with no time zone offset is already a clock time
                    dateTime = qtCreationDate;
                }
            }

            // Try QuickTime TagCreated instead

            if (!dateTime.HasValue)
            {
                var qtMovie = directories.OfType<QuickTimeMovieHeaderDirectory>().FirstOrDefault();
                if (qtMovie?.TryGetDateTime(QuickTimeMovieHeaderDirectory.TagCreated, out DateTime qtCreated) == true && IsPlausibleDate(qtCreated))
                    dateTime = qtCreated;
            }

            // Last resort, use the file's creation or last write time if no metadata date was found

            dateTime ??= GetFallbackTimestamp(filePath);

            metadata.DateCreated = dateTime.Value;
        }

        /// <summary>
        /// Attempts to extract geographic latitude and longitude information from the provided metadata directories and
        /// assigns the values to the specified image metadata object. GPS data from the EXIF metadata is preferred, but
        /// ISO 6709 and other latitude/longitude patterns are tried if there is none. If no valid location is found,
        /// latitude and longitude are left at 0. Missing or invalid location data does not cause an error.
        /// </summary>
        /// <param name="directories">The metadata directories read from the file.</param>
        /// <param name="metadata">The metadata object that Latitude and Longitude are stored on.</param>
        public static void ExtractLocation(IReadOnlyList<MetadataExtractor.Directory> directories, Globals.ImageMetadata metadata)
        {
            // Technically (0,0) is a valid coordinate in the Gulf of Guinea, but since it's unlikely that anyone
            // will take a photo there, we treat it as the value for "no location data".
            metadata.Latitude = 0;
            metadata.Longitude = 0;

            // Get EXIF GPS

            var gpsDirectory = directories.OfType<GpsDirectory>().FirstOrDefault();
            if (gpsDirectory != null && gpsDirectory.TryGetGeoLocation(out var location))
            {
                if (IsValidLatitudeLongitude(location.Latitude, location.Longitude))
                {
                    metadata.Latitude = location.Latitude;
                    metadata.Longitude = location.Longitude;
                    return;
                }
            }

            // Get XMP GPS (on Android, some iOS)

            var xmp = directories.OfType<XmpDirectory>().FirstOrDefault()?.XmpMeta;
            if (xmp != null)
            {
                string? lat = xmp.GetPropertyString("http://ns.adobe.com/exif/1.0/", "GPSLatitude");
                string? lon = xmp.GetPropertyString("http://ns.adobe.com/exif/1.0/", "GPSLongitude");

                bool haveLatitudeAndLongitude = !string.IsNullOrWhiteSpace(lat) && !string.IsNullOrWhiteSpace(lon);
                if (haveLatitudeAndLongitude && TrySetLocationFromText(metadata, $"{lat}, {lon}"))
                    return;

                // Some vendors store combined position
                string? position = xmp.GetPropertyString("http://ns.adobe.com/exif/1.0/", "GPSPosition");
                if (!string.IsNullOrWhiteSpace(position) && TrySetLocationFromText(metadata, position))
                    return;
            }

            // Scan all tags for ISO 6709 (used by Apple), decimal or DMS

            foreach (var directory in directories)
            {
                foreach (var tag in directory.Tags)
                {
                    string? value = directory.GetObject(tag.Type)?.ToString();
                    if (string.IsNullOrWhiteSpace(value))
                        continue;

                    if (TrySetLocationFromText(metadata, value))
                        return;
                }
            }
        }

        /// <summary>
        /// Parses a latitude and longitude from text and, if they make a valid location, stores them on the metadata.
        /// </summary>
        /// <param name="metadata">The metadata to store the location on.</param>
        /// <param name="text">The text to parse, in any format that TryParseLatLonString understands.</param>
        /// <returns>True if a valid location was found and stored; otherwise false, and the metadata is unchanged.</returns>
        private static bool TrySetLocationFromText(Globals.ImageMetadata metadata, string text)
        {
            if (!TryParseLatLonString(text, out var latitude, out var longitude))
                return false;

            if (!IsValidLatitudeLongitude(latitude, longitude))
                return false;

            metadata.Latitude = latitude;
            metadata.Longitude = longitude;
            return true;
        }

        /// <summary>
        /// Attempts to parse a latitude and longitude from a string in various common formats. Hemisphere letters
        /// are case-insensitive and extra whitespace is ignored. If the input is empty or in no supported format,
        /// parsing fails and both values are set to zero. The values are not checked for being in range.
        /// </summary>
        /// <param name="input">The input string containing latitude and longitude information. Supported formats include ISO 6709
        /// (+lat+lon), decimal degrees with hemisphere letters (e.g., "40.6892N 74.0445W"), degrees and decimal minutes
        /// (DM), and degrees-minutes-seconds (DMS).</param>
        /// <param name="latitude">The parsed latitude, or 0 if parsing failed.</param>
        /// <param name="longitude">The parsed longitude, or 0 if parsing failed.</param>
        /// <returns>true if the input string was successfully parsed into latitude and longitude values; otherwise, false.</returns>
        public static bool TryParseLatLonString(string input, out double latitude, out double longitude)
        {
            latitude = 0;
            longitude = 0;

            if (string.IsNullOrWhiteSpace(input))
                return false;

            input = input.Trim();

            // Normalise symbols for DMS parsing

            input = input.Replace("°", " deg ")
                         .Replace("º", " deg ")
                         .Replace('′', '\'')   // ′ prime
                         .Replace('’', '\'')   // ’ right single quote
                         .Replace('‘', '\'')   // ‘ left single quote
                         .Replace('″', '"')    // ″ double prime
                         .Replace('”', '"')    // ” right double quote
                         .Replace('“', '"')    // “ left double quote
                         .Replace("  ", " ");

            // ISO 6709: +lat+lon or -lat-lon

            var iso6709 = Iso6709().Match(input);
            if (iso6709.Success)
            {
                if (double.TryParse(iso6709.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out latitude) &&
                    double.TryParse(iso6709.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out longitude))
                    return true;
            }

            // Decimal degrees with hemisphere letters, e.g. 40.6892 N 74.0445 W

            var hemiMatch = DecimalWithHemisphere().Match(input);
            if (hemiMatch.Success)
            {
                if (double.TryParse(hemiMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out latitude) &&
                    double.TryParse(hemiMatch.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out longitude))
                {
                    if (hemiMatch.Groups[2].Value.Equals("S", StringComparison.OrdinalIgnoreCase)) latitude = -latitude;
                    if (hemiMatch.Groups[4].Value.Equals("W", StringComparison.OrdinalIgnoreCase)) longitude = -longitude;
                    return true;
                }
            }

            // DM style eg: 40,41.355N, 74,2.67E

            var dmMatches = DegreesDecimalMinutes().Matches(input);
            double? lat = null;
            double? lon = null;
            foreach (Match m in dmMatches)
            {
                if (m.Groups.Count != 4) continue;
                if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var deg)) continue;
                if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var min)) continue;

                double value = deg + (min / 60.0);
                string hemi = m.Groups[3].Value.ToUpperInvariant();

                // South and west are negative
                if (hemi == "S" || hemi == "W")
                    value = -value;

                if (hemi == "N" || hemi == "S")
                    lat = value;
                else if (hemi == "E" || hemi == "W")
                    lon = value;
            }
            if (lat.HasValue && lon.HasValue)
            {
                latitude = lat.Value;
                longitude = lon.Value;
                return true;
            }

            // Full DMS eg: 40 deg 41' 21.30" N, 74 deg 2' 40.20" E

            var dmsMatches = DegreesMinutesSeconds().Matches(input);
            lat = null;
            lon = null;
            foreach (Match m in dmsMatches)
            {
                if (m.Groups.Count != 5) continue;
                if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var deg)) continue;
                if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var min)) continue;
                if (!double.TryParse(m.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var sec)) continue;

                double value = deg + (min / 60.0) + (sec / 3600.0);
                string hemi = m.Groups[4].Value.ToUpperInvariant();

                // South and west are negative
                if (hemi == "S" || hemi == "W")
                    value = -value;

                if (hemi == "N" || hemi == "S")
                    lat = value;
                else if (hemi == "E" || hemi == "W")
                    lon = value;
            }
            if (lat.HasValue && lon.HasValue)
            {
                latitude = lat.Value;
                longitude = lon.Value;
                return true;
            }

            // Nothing matched
            return false;
        }

        /// <summary>
        /// Sets the location name from the latitude and longitude.
        /// </summary>
        /// <param name="metadata">The metadata object that LocationName is stored on.</param>
        public static void EnrichLocation(Globals.ImageMetadata metadata)
        {
            if (!metadata.HasLocation || Globals.GeoNamesLookup == null)
                return;

            GeoNamesLookup.Place? place;
            try
            {
                place = Globals.GeoNamesLookup.FindNearest(metadata.Latitude, metadata.Longitude);
            }
            catch (Exception ex)
            {
                Logger.Write($"Geo lookup failed for {Path.GetFileName(metadata.FileName)}: {ex.Message}", true);
                return;
            }

            if (place != null)
                metadata.LocationName = place.Name;
        }

        /// <summary>
        /// Returns the earlier of the file's creation time and last write time.
        /// </summary>
        /// <param name="filePath">The path to the file.</param>
        /// <returns>The earlier of the file's creation time and last write time.</returns>
        private static DateTime GetFallbackTimestamp(string filePath)
        {
            DateTime creationTime = File.GetCreationTime(filePath);
            DateTime lastWriteTime = File.GetLastWriteTime(filePath);

            DateTime fallback = lastWriteTime;
            string fallbackSource = "last write time";
            if (creationTime < lastWriteTime)
            {
                fallback = creationTime;
                fallbackSource = "creation time";
            }

            Logger.Write($"Falling back to {fallbackSource} in {Path.GetFileName(filePath)}: {fallback}", true);
            return fallback;
        }

        /// <summary>
        /// Returns whether the file is a photo or video that has not been excluded, going by its extension.
        /// </summary>
        /// <param name="filePath">The path to the file to check.</param>
        /// <returns>True if the extension is a photo or video type that has not been excluded.</returns>
        public static bool IsMediaFile(string filePath)
        {
            string ext = Path.GetExtension(filePath);

            // Only return true if we are not excluding photos and the extension is in the photo list
            if (!Globals.NoPhotos && PhotoExtensions.Contains(ext))
                return true;

            // Only return true if we are not excluding videos and the extension is in the video list
            if (!Globals.NoVideos && VideoExtensions.Contains(ext))
                return true;

            // We aren't interested in this file type
            return false;
        }

        /// <summary>
        /// Generates an album name from a list of items, using up to four of the most
        /// frequently occurring location names. Ties in frequency are resolved by
        /// the order of first appearance.
        /// </summary>
        /// <param name="items">The media files in the album, in date order.</param>
        /// <returns>The album name, for example "Paris and Versailles", with the append format applied if there is one.</returns>
        public static string GenerateAlbumNameFromLocations(List<Globals.ImageMetadata> items)
        {
            const int MaxLocations = 4;

            var filteredLocations = items
                .Select(p => p.LocationName?.Trim())
                .Where(name => !string.IsNullOrEmpty(name))
                .ToList();

            // Count frequencies
            Dictionary<string, int> locationCounts = [];
            foreach (var loc in filteredLocations)
                if (loc != null)
                    locationCounts[loc] = locationCounts.GetValueOrDefault(loc) + 1;

            // Identify top N frequent locations
            var topLocations = locationCounts
                .OrderByDescending(kvp => kvp.Value)
                .Take(MaxLocations)
                .Select(kvp => kvp.Key)
                .ToHashSet();

            // Preserve order of first appearance, filtering only top locations
            List<string> orderedTopLocations = [];
            HashSet<string> seen = [];

            foreach (var loc in filteredLocations)
            {
                if (loc != null && topLocations.Contains(loc) && seen.Add(loc))
                    orderedTopLocations.Add(loc);
            }

            // If no locations were found, add a default "Unknown Location"
            if (orderedTopLocations.Count == 0)
                orderedTopLocations.Add("Unknown Location");

            // Format the album name with "and" for the last item
            string albumName = GrammarHelper.FormatListWithAnd(orderedTopLocations);

            // Append the date if specified
            if (!string.IsNullOrEmpty(Globals.AppendFormat) && items.Count > 0)
            {
                DateTime firstDate = items[0].DateCreated;
                albumName += $" ({firstDate.ToString(Globals.AppendFormat, CultureInfo.CurrentCulture)})";
            }

            return albumName;
        }

        /// <summary>
        /// Iterates through Globals.ImageMetadataList and imputes missing or invalid GPS data
        /// for items where Latitude and Longitude are zero. Each missing location is filled
        /// from the nearest previous or next item with valid GPS within the time threshold
        /// defined by Globals.TimeThreshold. Items without a nearby anchor remain at (0,0).
        /// </summary>
        public static void ImputeMissingLocationData()
        {
            if (Globals.DistanceThreshold == 0)
                return;  // Distance threshold is zero, so skip imputation

            // Count items with missing/invalid GPS
            int count = Globals.ImageMetadataList.Count(x => !x.HasLocation);

            // If this is zero, then everything has GPS data, so there is nothing to do
            if (count == 0)
                return;

            // If all the files are missing/invalid, then we cannot impute anything
            if (count == Globals.ImageMetadataList.Count)
                return; 

            Logger.Write($"Inferring missing/invalid GPS data for {GrammarHelper.Pluralise(count, "file", "files")}...");

            TimeSpan threshold = TimeSpan.FromHours(Globals.TimeThreshold);

            for (int i = 0; i < Globals.ImageMetadataList.Count; i++)
            {
                var curr = Globals.ImageMetadataList[i];

                // Skip if GPS already present
                if (curr.HasLocation)
                    continue;

                // Find previous anchor within threshold
                Globals.ImageMetadata? prevAnchor = null;
                for (int j = i - 1; j >= 0; j--)
                {
                    var candidate = Globals.ImageMetadataList[j];

                    // The list is sorted by date, so everything earlier is also too far away
                    if ((curr.DateCreated - candidate.DateCreated) > threshold)
                        break;

                    if (candidate.HasLocation)
                    {
                        prevAnchor = candidate;
                        break;
                    }
                }

                // Find next anchor within threshold
                Globals.ImageMetadata? nextAnchor = null;
                for (int j = i + 1; j < Globals.ImageMetadataList.Count; j++)
                {
                    var candidate = Globals.ImageMetadataList[j];

                    // The list is sorted by date, so everything later is also too far away
                    if ((candidate.DateCreated - curr.DateCreated) > threshold)
                        break;

                    if (candidate.HasLocation)
                    {
                        nextAnchor = candidate;
                        break;
                    }
                }

                // Now lets pick the closest anchor
                Globals.ImageMetadata? chosenAnchor;
                Globals.ImageMetadata? rejectedAnchor = null;
                TimeSpan timeGap;

                // If we have both anchors, pick the closest one
                if (prevAnchor != null && nextAnchor != null)
                {
                    TimeSpan prevDiff = (curr.DateCreated - prevAnchor.DateCreated).Duration();
                    TimeSpan nextDiff = (nextAnchor.DateCreated - curr.DateCreated).Duration();

                    if (prevDiff <= nextDiff)
                    {
                        chosenAnchor = prevAnchor;
                        rejectedAnchor = nextAnchor;
                        timeGap = prevDiff;
                    }
                    else
                    {
                        chosenAnchor = nextAnchor;
                        rejectedAnchor = prevAnchor;
                        timeGap = nextDiff;
                    }
                }
                else if (prevAnchor != null)  // Only previous anchor available
                {
                    chosenAnchor = prevAnchor;
                    timeGap = (curr.DateCreated - prevAnchor.DateCreated).Duration();
                }
                else if (nextAnchor != null)  // Only next anchor available
                {
                    chosenAnchor = nextAnchor;
                    timeGap = (nextAnchor.DateCreated - curr.DateCreated).Duration();
                }
                else  // Neither anchor is within the time threshold, so there is nothing to impute from
                {
                    continue;
                }

                // Copy location data
                curr.Latitude = chosenAnchor.Latitude;
                curr.Longitude = chosenAnchor.Longitude;
                curr.LocationName = chosenAnchor.LocationName;

                // Build log message with hh:mm:ss format
                string logMsg = $"Imputed location for {Path.GetFileName(curr.FileName)}: " +
                                $"Lat={curr.Latitude:F6}, Long={curr.Longitude:F6}, Name={curr.LocationName}, " +
                                $"from {Path.GetFileName(chosenAnchor.FileName)} ({timeGap:hh\\:mm\\:ss})";

                if (rejectedAnchor != null)
                {
                    TimeSpan rejectedGap = (curr.DateCreated - rejectedAnchor.DateCreated).Duration();
                    logMsg += $", rejected {Path.GetFileName(rejectedAnchor.FileName)}: Name={rejectedAnchor.LocationName} ({rejectedGap:hh\\:mm\\:ss})";
                }

                Logger.Write(logMsg, true);
            }
        }

        /// <summary>
        /// Returns whether the latitude and longitude form a usable coordinate. (0, 0) is treated as invalid, even
        /// though it is within range, because it means there is no location. Whether the
        /// coordinate is on land or water is not checked.
        /// </summary>
        /// <param name="latitude">The latitude component of the coordinate, in degrees. Must be in the range -90 to 90.</param>
        /// <param name="longitude">The longitude component of the coordinate, in degrees. Must be in the range -180 to 180.</param>
        /// <returns>True if both values are within their valid ranges and the coordinate is not (0, 0).</returns>
        private static bool IsValidLatitudeLongitude(double latitude, double longitude)
        {
            return latitude >= -90 && latitude <= 90
                    && longitude >= -180 && longitude <= 180
                    && !(latitude == 0 && longitude == 0);
        }

        /// <summary>Matches an ISO 6709 location string, such as +22.3193+114.1694/.</summary>
        [GeneratedRegex(@"^([+-]\d{1,2}(?:\.\d+)?)\s*,?\s*([+-]\d{1,3}(?:\.\d+)?)(?:[+-]\d+(?:\.\d+)?)?/?$")]
        private static partial Regex Iso6709();

        /// <summary>Matches decimal degrees with hemisphere letters, such as 22.3193 N, 114.1694 E.</summary>
        [GeneratedRegex(@"(-?\d{1,2}(?:\.\d+)?)\s*([NS])[, ]+\s*(-?\d{1,3}(?:\.\d+)?)\s*([EW])", RegexOptions.IgnoreCase, "en-GB")]
        private static partial Regex DecimalWithHemisphere();

        /// <summary>Matches degrees and decimal minutes with a hemisphere letter, such as 22,19.16N.</summary>
        [GeneratedRegex(@"(\d{1,3}),(\d{1,2}(?:\.\d+)?)\s*([NSEW])", RegexOptions.IgnoreCase, "en-GB")]
        private static partial Regex DegreesDecimalMinutes();

        /// <summary>Matches degrees, minutes and seconds, such as 22 deg 19' 9.5" N.</summary>
        [GeneratedRegex(@"(\d{1,3})\s*deg\s*(\d{1,2})'\s*(\d{1,2}(?:\.\d+)?)""\s*([NSEW])", RegexOptions.IgnoreCase, "en-GB")]
        private static partial Regex DegreesMinutesSeconds();
    }
}
