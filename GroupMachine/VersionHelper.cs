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
    /// Formats version numbers for display.
    /// </summary>
    internal sealed class VersionHelper
    {
        /// <summary>
        /// Formats a version as major.minor.revision, adding "(dev build X)" when the build number is above 0.
        /// </summary>
        /// <param name="netVersion">The .NET version to format, or null if there is none.</param>
        /// <returns>The version as major.minor.revision, or "0.0.0" if netVersion is null.</returns>
        public static string OutputVersion(Version? netVersion)
        {
            if (netVersion == null)
                return "0.0.0";

            // Use major.minor.revision from version, defaulting patch to 0 if missing
            int major = netVersion.Major;
            int minor = netVersion.Minor;
            int revision = netVersion.Revision;
            if (revision < 0)
                revision = 0;

            // Build the base semantic version string
            string result = $"{major}.{minor}.{revision}";

            // Append "(dev build x)" if build is greater than 0
            if (netVersion.Build > 0)
                result += $" (dev build {netVersion.Build})";

            return result;
        }
    }
}
