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

namespace GroupMachine
{
    /// <summary>
    /// Utility class for geographic calculations.
    /// </summary>
    internal static class GeoUtils
    {
        /// <summary>
        /// Returns the Haversine distance in kilometres between two points.
        /// </summary>
        /// <param name="lat1">The latitude of the first point, in decimal degrees.</param>
        /// <param name="lon1">The longitude of the first point, in decimal degrees.</param>
        /// <param name="lat2">The latitude of the second point, in decimal degrees.</param>
        /// <param name="lon2">The longitude of the second point, in decimal degrees.</param>
        /// <returns>The distance between the points, in kilometres.</returns>
        public static double Haversine(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371;  // Earth radius in km
            double dLat = ToRad(lat2 - lat1);
            double dLon = ToRad(lon2 - lon1);

            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) *
                       Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

            double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return R * c;
        }

        /// <summary>
        /// Converts an angle from degrees to radians.
        /// </summary>
        /// <param name="angle">The angle in degrees to be converted.</param>
        /// <returns>The equivalent angle in radians.</returns>
        private static double ToRad(double angle) => angle * Math.PI / 180.0;
    }
}
