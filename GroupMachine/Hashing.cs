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

using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace GroupMachine
{
    /// <summary>
    /// Hashes files so duplicates can be detected.
    /// </summary>
    internal sealed class Hashing
    {
        /// <summary>Prebuilt CRC64 lookup table (ECMA polynomial).</summary>
        private static readonly ulong[] Crc64Table = BuildTable(0xC96C5795D7870F42UL);

        /// <summary>
        /// Parses a hash mode name such as crc or sha256.
        /// </summary>
        /// <param name="input">The text from the command line, such as crc, md5, sha or sha256.</param>
        /// <returns>The matching hash mode. If the text is not valid, the usage message is shown and the program exits.</returns>
        public static Globals.HashMode TryParseHashMode(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                ConsoleOutput.ShowUsage("Invalid hashing algorithm: use crc, md5 or sha");
                return Globals.HashMode.CRC;  // Never reached, but required to satisfy the compiler
            }

            // Normalise to lower case and strip digits, so "md5" and "sha256" are accepted
            string normalised = string.Concat(input.ToLowerInvariant().Where(c => !char.IsDigit(c)));

            switch (normalised)
            {
                case "crc": return Globals.HashMode.CRC;
                case "md": return Globals.HashMode.MD5;
                case "sha": return Globals.HashMode.SHA;
                default:
                    ConsoleOutput.ShowUsage("Invalid hashing algorithm: " + input);
                    return Globals.HashMode.CRC;  // unreachable, but required
            }
        }

        /// <summary>
        /// Computes the hash of a file using the configured hash mode.
        /// </summary>
        /// <param name="path">Path to the file whose hash should be computed.</param>
        /// <returns>Byte array representing the computed hash.</returns>
        internal static byte[] ComputeFileHash(string path)
        {
            return Globals.DuplicateCheckMode switch
            {
                Globals.HashMode.CRC => ComputeCRC64(path),
                Globals.HashMode.MD5 => ComputeMD5(path),
                Globals.HashMode.SHA => ComputeSHA(path),
                _ => ComputeCRC64(path)  // Default to CRC64 if unknown mode
            };
        }

        /// <summary>
        /// Compares the contents of two files to determine if they are identical,
        /// using the selected hashing algorithm. First checks file sizes for a quick pre-check.
        /// The hash of the first file is passed in, so a caller comparing one file against many
        /// candidates only needs to hash it once.
        /// </summary>
        /// <param name="path1">The file path of the first file to compare.</param>
        /// <param name="hash1">The hash of the first file, already worked out with ComputeFileHash.</param>
        /// <param name="path2">The file path of the second file to compare.</param>
        /// <returns>True if the contents of the two files are identical.</returns>
        internal static bool FilesAreEqual(string path1, byte[] hash1, string path2)
        {
            // First, check file sizes for a quick pre-check
            var fi1 = new FileInfo(path1);
            var fi2 = new FileInfo(path2);

            if (fi1.Length != fi2.Length)
                return false;

            // File sizes are the same, hash the second file and compare
            var hash2 = ComputeFileHash(path2);
            return hash1.SequenceEqual(hash2);
        }

        /// <summary>
        /// Computes a CRC64 hash of the first 64 KiB of a file, which keeps it fast. Used for duplicate detection.
        /// </summary>
        /// <param name="path">The file to hash.</param>
        /// <returns>The 8-byte hash.</returns>
        private static byte[] ComputeCRC64(string path)
        {
            const int BufferSize = 8192;
            const int MaxBytes = 64 * 1024;  // 64 KiB
            byte[] buffer = new byte[BufferSize];
            ulong crc = ulong.MaxValue;
            int totalRead = 0;

            using (var stream = File.OpenRead(path))
            {
                while (totalRead < MaxBytes)
                {
                    int bytesToRead = Math.Min(BufferSize, MaxBytes - totalRead);
                    int bytesRead = stream.Read(buffer, 0, bytesToRead);

                    // The file is shorter than the limit and we've reached the end of it
                    if (bytesRead == 0)
                        break;

                    for (int i = 0; i < bytesRead; i++)
                    {
                        byte index = (byte)(crc ^ buffer[i]);
                        crc = Crc64Table[index] ^ (crc >> 8);
                    }

                    totalRead += bytesRead;
                }
            }

            // convert ulong CRC to byte[]
            byte[] result = BitConverter.GetBytes(~crc);
            if (BitConverter.IsLittleEndian)
                Array.Reverse(result);

            return result;
        }

        /// <summary>
        /// Builds the CRC64 lookup table for the polynomial.
        /// </summary>
        /// <param name="poly">The polynomial that the table is built from.</param>
        /// <returns>The 256-entry lookup table.</returns>
        private static ulong[] BuildTable(ulong poly)
        {
            var table = new ulong[256];
            for (int i = 0; i < 256; i++)
            {
                ulong crc = (ulong)i;
                for (int j = 0; j < 8; j++)
                {
                    if ((crc & 1) != 0)
                        crc = poly ^ (crc >> 1);
                    else
                        crc >>= 1;
                }

                table[i] = crc;
            }
            return table;
        }

        /// <summary>
        /// Computes an MD5 hash of the whole file for duplicate detection.
        /// MD5 is not secure, but it is safe for non-cryptographic duplicate detection.
        /// </summary>
        /// <param name="path">The file to hash.</param>
        /// <returns>The 16-byte hash.</returns>
        [System.Diagnostics.CodeAnalysis.SuppressMessage(
            "Security", "CA5351:Do Not Use Broken Cryptographic Algorithms",
            Justification = "MD5 is safe for non-cryptographic duplicate detection.")]
        private static byte[] ComputeMD5(string path)
        {
            using var stream = File.OpenRead(path);
            using var md5 = MD5.Create();
            return md5.ComputeHash(stream);
        }

        /// <summary>
        /// Computes a SHA hash of the whole file. Uses SHA-512 on 64-bit platforms, SHA-256 otherwise.
        /// </summary>
        /// <param name="path">The file to hash.</param>
        /// <returns>The hash.</returns>
        internal static byte[] ComputeSHA(string path)
        {
            using var stream = File.OpenRead(path);
            using HashAlgorithm hashAlgorithm = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 or Architecture.Arm64 => SHA512.Create(),
                _ => SHA256.Create()
            };
            return hashAlgorithm.ComputeHash(stream);
        }
    }
}
