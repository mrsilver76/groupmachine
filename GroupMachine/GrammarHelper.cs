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
    /// Pluralises words and formats lists with a conjunction before the last item.
    /// </summary>
    internal sealed class GrammarHelper
    {
        /// <summary>
        /// Pluralises a string based on the number provided.
        /// </summary>
        /// <param name="number">The count.</param>
        /// <param name="singular">The word to use when the count is 1.</param>
        /// <param name="plural">The word to use for any other count.</param>
        /// <returns>The count followed by the right word, for example "1 file" or "1,234 files".</returns>
        public static string Pluralise(int number, string singular, string plural)
        {
            if (number == 1)
                return $"{number} {singular}";

            return $"{number:N0} {plural}";
        }

        /// <summary>
        /// Cleans the names for use in a folder name and joins them with commas and "and" before the last one.
        /// </summary>
        /// <param name="items">The names to join.</param>
        /// <returns>The joined names, for example "A, B, and C". Empty if there are none.</returns>
        public static string FormatListWithAnd(List<string> items)
        {
            var sanitised = items
                .Select(MediaProcessor.SanitiseForFolderName)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();

            return sanitised.Count switch
            {
                0 => string.Empty,
                1 => sanitised[0],
                2 => $"{sanitised[0]} and {sanitised[1]}",
                _ => string.Join(", ", sanitised.Take(sanitised.Count - 1)) + ", and " + sanitised.Last()  // Use oxford comma to avoid ambiguity, especially for non-English languages
            };
        }
    }
}
