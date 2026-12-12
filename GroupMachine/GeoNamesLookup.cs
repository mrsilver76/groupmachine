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

using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;
using System.Globalization;

namespace GroupMachine
{
    /// <summary>
    /// GeoNamesLookup provides functionality to load and query the GeoNames database for geographic places.
    /// </summary>
    internal sealed class GeoNamesLookup
    {
        /// <summary>Spatial index of the GeoNames places, for fast lookups.</summary>
        private readonly STRtree<Place> _index = new();

        /// <summary>Spatial index of the photo locations, used to skip GeoNames places that are far from every photo.</summary>
        private static readonly STRtree<Coordinate> _photoTree = new();

        /// <summary>Widest search distance in km. The last search tier uses it, and so does the check on whether to load a place.</summary>
        private const double MaxSearchKm = 100.0;

        /// <summary>Size in degrees of the box used to pick candidates from the spatial index. See CandidateBoxes.</summary>
        private const double SearchBoxDegrees = 5.0;

        /// <summary>A place found by a search, with its distance from the search point in kilometres.</summary>
        private sealed record PlaceDistance(Place Place, double Distance);

        /// <summary>
        /// A GeoNames place.
        /// </summary>
        internal sealed record Place
        {
            /// <summary>Name of the place (e.g. "Eiffel Tower")</summary>
            public string? Name { get; init; }

            /// <summary>Latitude in decimal degrees</summary>
            public double Latitude { get; init; }

            /// <summary>Longitude in decimal degrees</summary>
            public double Longitude { get; init; }

            /// <summary>Administrative region (e.g. state or province)</summary>
            public string? Admin1 { get; init; }

            /// <summary>Country code (e.g. "FR" for France)</summary>
            public string? Country { get; init; }

            /// <summary>Population of the place, if available</summary>
            public int Population { get; init; }

            /// <summary>Feature class (e.g. "P" for populated place, "S" for spot feature)</summary>
            public string? FeatureClass { get; init; }

            /// <summary>Feature code (e.g. "S.CSTL" for castle, "P.PPL" for populated place)</summary>
            public string? FeatureCode { get; init; }
        }

        /// <summary>Populated places used at precision 1: capitals, regional seats and other towns.</summary>
        private static readonly HashSet<string> Level1PlaceCodes = new(StringComparer.OrdinalIgnoreCase) { "PPLC", "PPLA", "PPLA2", "PPL" };

        /// <summary>Region codes used at precision 1: ADM2 and ADM3.</summary>
        private static readonly HashSet<string> Level1AdminCodes = new(StringComparer.OrdinalIgnoreCase) { "ADM2", "ADM3" };

        /// <summary>Region codes used at precisions 2 and 3: ADM3 and ADM4.</summary>
        private static readonly HashSet<string> Level2AdminCodes = new(StringComparer.OrdinalIgnoreCase) { "ADM3", "ADM4" };

        /// <summary>Country code (PCLI), allowed as a region at every precision so a photo with nothing smaller nearby can still be named.</summary>
        private static readonly HashSet<string> FallbackAdminCodes = new(StringComparer.OrdinalIgnoreCase) { "PCLI" };

        /// <summary>
        /// Feature codes for landmarks that are worth naming an album after.
        /// </summary>
        private static readonly HashSet<string> AllowedSpotFeatures =
            [
            // Iconic cultural landmarks
            "S.CSTL",    // castle
            "S.MNMT",    // monument
            "S.PAL",     // palace
            "S.TMPL",    // temple
            "S.MSQE",    // mosque
            "S.CH",      // church
            "S.THTR",    // theatre
            "S.OPRA",    // opera house

            // Historical and archaeological
            "S.HSTS",    // historical site
            "S.ANS",     // archaeological site
            "S.RUIN",    // ruin
            "S.TMB",     // tomb
            "S.PYRS",    // pyramids

            // Natural or urban landmarks
            "S.LTHSE",   // lighthouse
            "S.TOWR",    // tower
            "S.ARCH",    // arch
            "S.CAVE",    // cave
            "S.PIER",    // pier
            "S.QUAY",    // quay
            "S.GDN",     // garden
            "S.SQR",     // public square

            // Iconic institutions or activities
            "S.MUS",     // museum
            "S.ZOO",     // zoo
            "S.UNIV",    // university (famous ones)
            "S.LIBR",    // library (public-facing only, e.g. British Library)
            "S.STDM",    // stadium
            "S.RECG",    // golf course
            "S.MAR",     // marina
            "S.RSRT",    // resort
            "S.SPA",     // spa
            "S.MSSN",    // religious mission (if visible)
            "S.SHRN",    // shrine
        ];

        /// <summary>
        /// Feature codes for seas, gulfs and straits.
        /// </summary>
        private static readonly HashSet<string> AllowedHydrographicFeatures =
        [
            "SEA",       // sea
            "GULF",      // gulf
            "STRAIT"     // strait
        ];

        /// <summary>
        /// Loads a GeoNames database from the specified file and populates the spatial index with relevant places.
        /// The file is read line by line. Entries without valid coordinates, or without a relevant feature class and
        /// code, are skipped, and a progress bar shows how far through the file it is.
        /// </summary>
        /// <param name="filePath">The path to the GeoNames database file. The file must be a tab-delimited text file.</param>
        /// <returns>False if the database has no places near the media (already reported), true otherwise.</returns>
        public bool LoadFromFile(string filePath)
        {
            // First build a spatial index of all the photo locations so we can filter out GeoNames places that
            // are too far away from any media content
            BuildPhotoTree();

            Logger.Write("Loading GeoNames database...");

            var fileInfo = new FileInfo(filePath);
            long totalKb = fileInfo.Length / 1024;
            ProgressBar.Total = (int)Math.Min(totalKb, int.MaxValue);
            ProgressBar.Completed = 0;
            ProgressBar.Start();

            int count = 0;
            int total = 0;

            using (var reader = new StreamReader(filePath))
            {
                string? line;

                while ((line = reader.ReadLine()) != null)
                {
                    long bytesReadKb = reader.BaseStream.Position / 1024;
                    ProgressBar.Completed = (int)Math.Min(bytesReadKb, ProgressBar.Total);

                    if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
                        continue;

                    var parts = line.Split('\t');
                    if (parts.Length < 16)
                        continue;

                    string featureClass = parts[6];
                    string featureCode = parts[7];

                    // Don't add this to the database if it's not a feature class or code we're interested in
                    if (!IsRelevantFeature(featureClass, featureCode))
                        continue;

                    // Make sure latitude and longitude aren't invalid
                    if (!double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat))
                        continue;
                    if (!double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
                        continue;

                    total++;

                    // Don't add this to the database if it's over 100km from any media content
                    if (!IsRelevantPlace(lat, lon))
                        continue;

                    // Population is optional in the GeoNames file, so treat a missing or bad value as zero
                    if (!int.TryParse(parts[14], NumberStyles.Integer, CultureInfo.InvariantCulture, out int population))
                        population = 0;

                    // Add to places database
                    var place = new Place
                    {
                        Name = parts[1],
                        Latitude = lat,
                        Longitude = lon,
                        Admin1 = parts[10],
                        Country = parts[8],
                        Population = population,
                        FeatureClass = featureClass,
                        FeatureCode = featureCode
                    };

                    var envelope = new Envelope(lon, lon, lat, lat);
                    _index.Insert(envelope, place);

                    count++;
                }
            }

            ProgressBar.Stop();
            Logger.Write($"Loaded {GrammarHelper.Pluralise(count, "relevant place", "relevant places")} from {GrammarHelper.Pluralise(total, "entry", "entries")}.");

            // If the count is zero then the selected GeoNames database does not cover the locations in the media (Program
            // only gets here if some of the media has GPS data). There's no point trying to continue because the user will
            // end up with date ranges, which can be achieved by not using a GeoNames database at all.

            if (count == 0)
            {
                Console.WriteLine();
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("  ⚠️ No matching places were found in the GeoNames database!");
                Console.ResetColor();
                Console.WriteLine("      The selected database is probably for the wrong country.");
                Console.WriteLine("      Try the 'allCountries' database for worldwide coverage.");
                return false;
            }

            Logger.Write("Building spatial index...");
            _index.Build();
            return true;
        }

        /// <summary>
        /// Returns whether a place with this feature class and code is used at the current location precision
        /// level. Level 1 includes only major places and administrative regions, level 2
        /// includes all places and more administrative regions, and level 3 also includes selected spot features.
        /// </summary>
        /// <param name="fc">The feature class, represented as a single character (e.g., "P" for places, "A" for administrative regions).</param>
        /// <param name="fcode">The feature code within the class, for example "PPL".</param>
        /// <returns>True if the feature is relevant at the current location precision level.</returns>
        private static bool IsRelevantFeature(string fc, string fcode)
        {
            return Globals.LocationPrecision switch
            {
                1 => fc switch  // Level 1 precision includes only major places and admin regions
                {
                    "P" => Level1PlaceCodes.Contains(fcode),
                    "L" => true,
                    "A" => Level1AdminCodes.Contains(fcode) || FallbackAdminCodes.Contains(fcode),
                    "H" => AllowedHydrographicFeatures.Contains(fcode),
                    _ => false
                },
                2 => fc switch  // Level 2 precision includes places and admin regions
                {
                    "P" => true,
                    "L" => true,
                    "A" => Level2AdminCodes.Contains(fcode) || FallbackAdminCodes.Contains(fcode),
                    "H" => AllowedHydrographicFeatures.Contains(fcode),
                    _ => false
                },
                _ => fc switch  // Level 3 (default) precision includes places, admin regions, and selected spot features
                {
                    "P" => true,
                    "L" => true,
                    "S" => AllowedSpotFeatures.Contains($"{fc}.{fcode}"),
                    "A" => Level2AdminCodes.Contains(fcode) || FallbackAdminCodes.Contains(fcode),
                    "H" => AllowedHydrographicFeatures.Contains(fcode),
                    _ => false
                },
            };
        }

        /// <summary>
        /// Builds a spatial index of the photos that have GPS, so that places far from any media are not loaded.
        /// </summary>
        private static void BuildPhotoTree()
        {
            foreach (var image in Globals.ImageMetadataList)
            {
                // Ignore missing/invalid GPS coordinates
                if (!image.HasLocation)
                    continue;

                var coordinate = new Coordinate(image.Longitude, image.Latitude);

                _photoTree.Insert(
                    new Envelope(
                        coordinate.X,
                        coordinate.X,
                        coordinate.Y,
                        coordinate.Y),
                    coordinate);
            }

            Logger.Write($"Inserted {_photoTree.Count} photo locations into spatial index", true);
        }

        /// <summary>
        /// Returns whether a point is within MaxSearchKm of any photo location in the spatial index. Places farther
        /// away are not loaded.
        /// </summary>
        /// <param name="lat">The latitude of the place, in decimal degrees.</param>
        /// <param name="lon">The longitude of the place, in decimal degrees.</param>
        /// <returns>True if a photo was taken within MaxSearchKm of the place.</returns>
        private static bool IsRelevantPlace(double lat, double lon)
        {
            foreach (var box in CandidateBoxes(lat, lon))
            {
                foreach (var photo in _photoTree.Query(box))
                {
                    // Coordinate.X is the longitude and Coordinate.Y is the latitude
                    if (GeoUtils.Haversine(lat, lon, photo.Y, photo.X) <= MaxSearchKm)
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Finds the place to name a location after. It tries a landmark within 100 m (location precision 3
        /// only), then a local feature within 1 km, then a populated place within 10 km. Failing that, it takes
        /// the nearest hydrographic feature, administrative region or populated place within 100 km, in that order.
        /// </summary>
        /// <param name="latitude">The latitude of the location to search.</param>
        /// <param name="longitude">The longitude of the location to search.</param>
        /// <returns>The best matching place, or null if no suitable location is found.</returns>
        public Place? FindNearest(double latitude, double longitude)
        {
            // Note to self: this logic could be optimised to avoid multiple queries and distance
            // calculations, but for now it's clear, works well and (thankfully) is extremely fast
            // at looking up places in the spatial index.

            // First try to find interesting landmarks (spot features) within 100 m that are
            // likely to be the subject of a photo or video. If you can see it, then it's
            // probably worth naming the album after it.

            if (Globals.LocationPrecision == 3)  // Only level 3 precision loads spot features
            {
                var landmark = QueryNearby(latitude, longitude, 0.1)
                    .Where(x =>
                        x.Place.FeatureClass == "S" &&
                        AllowedSpotFeatures.Contains($"{x.Place.FeatureClass}.{x.Place.FeatureCode}"))
                    .OrderBy(x => x.Distance)
                    .FirstOrDefault();

                if (landmark != null)
                    return landmark.Place;
            }

            // If no landmark was found, look for a nearby local feature within 1 km.
            // Administrative regions, hydrographic features and spot features are
            // deliberately excluded from this search.

            var localFeature = QueryNearby(latitude, longitude, 1.0)
                .Where(x => x.Place.FeatureClass == "L")
                .OrderBy(x => x.Distance)
                .FirstOrDefault();

            if (localFeature != null)
                return localFeature.Place;

            // If no local feature was found, look for the nearest populated place within 10 km.

            var nearbySettlement = QueryNearby(latitude, longitude, 10.0)
                .Where(x => x.Place.FeatureClass == "P")
                .OrderBy(x => x.Distance)
                .FirstOrDefault();

            if (nearbySettlement != null)
                return nearbySettlement.Place;

            // As a final fallback, search within 100 km. Hydrographic features come first, then administrative
            // regions, then populated places. Within each type the nearest one wins.

            var regionalCandidates = QueryNearby(latitude, longitude, MaxSearchKm)
                .OrderBy(x => x.Distance)
                .ToList();

            // Check for the nearest preferred hydrographic feature (such as a sea, gulf or strait)
            // first. This gives a useful album name for offshore photos without selecting a specific
            // feature such as a bay or channel

            var waterFeature = regionalCandidates
                .FirstOrDefault(x => x.Place.FeatureClass == "H");

            if (waterFeature != null)
                return waterFeature.Place;

            // If no hydrographic feature found, check for the nearest administrative region

            var administrativeArea = regionalCandidates
                .FirstOrDefault(x => x.Place.FeatureClass == "A");

            if (administrativeArea != null)
                return administrativeArea.Place;

            // If no administrative region found, check for the nearest populated place

            var populatedPlace = regionalCandidates.FirstOrDefault(x => x.Place.FeatureClass == "P");

            if (populatedPlace != null)
                return populatedPlace.Place;

            // Give up if no suitable place was found within 100 km

            Logger.Write($"No nearby place found for ({latitude}, {longitude}) within 100 km.", true);
            return null;
        }

        /// <summary>
        /// Returns the search box (or boxes) around a point. The spatial index can only be asked for everything
        /// inside a rectangle, not everything within a distance, so we ask for a rectangle that is bigger than we
        /// need and check the real distance afterwards. SearchBoxDegrees of latitude is about 555 km, far more than
        /// MaxSearchKm. Degrees of longitude get shorter towards the poles, so the box only covers MaxSearchKm of
        /// longitude up to about 80 degrees north or south.
        /// Near the +/-180 degree line, a place can be close by but have a longitude of the opposite sign, so a
        /// second box shifted by 360 degrees is added to catch it. The boxes never overlap, so a place cannot be
        /// returned twice.
        /// </summary>
        /// <param name="lat">The latitude of the point, in decimal degrees.</param>
        /// <param name="lon">The longitude of the point, in decimal degrees.</param>
        /// <returns>One box, or two if the search crosses the +/-180 degree line.</returns>
        private static List<Envelope> CandidateBoxes(double lat, double lon)
        {
            double west = lon - SearchBoxDegrees;
            double east = lon + SearchBoxDegrees;
            double south = lat - SearchBoxDegrees;
            double north = lat + SearchBoxDegrees;

            List<Envelope> boxes = [new(west, east, south, north)];

            if (west < -180.0)
                boxes.Add(new Envelope(west + 360.0, east + 360.0, south, north));
            if (east > 180.0)
                boxes.Add(new Envelope(west - 360.0, east - 360.0, south, north));

            return boxes;
        }

        /// <summary>
        /// Finds the places in the spatial index that are within a given distance of a point.
        /// </summary>
        /// <param name="latitude">The latitude of the point, in decimal degrees.</param>
        /// <param name="longitude">The longitude of the point, in decimal degrees.</param>
        /// <param name="radiusKm">The maximum distance, in kilometres.</param>
        /// <returns>The places within the distance, each with its distance from the point in kilometres.</returns>
        private List<PlaceDistance> QueryNearby(double latitude, double longitude, double radiusKm)
        {
            List<PlaceDistance> results = [];

            foreach (var box in CandidateBoxes(latitude, longitude))
            {
                foreach (var place in _index.Query(box))
                {
                    double distance = GeoUtils.Haversine(latitude, longitude, place.Latitude, place.Longitude);
                    if (distance <= radiusKm)
                        results.Add(new PlaceDistance(place, distance));
                }
            }

            return results;
        }
    }
}