using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Makes the GUID of an entity that the reader regenerates (requirement W16). The result depends only on the input files, so
    /// two loads of the same files give the same GUIDs. The GUID is a UUIDv8: 128 bits from two FNV-1a 64-bit hashes of the input,
    /// with the version nibble set to 8 and the RFC 4122 variant bits set.
    ///
    /// The input is the original GUID text, the file name, the location in the file and an occurrence index, joined with <c>|</c>.
    /// A collision with a GUID already in use is hashed again with a counter appended.
    /// </summary>
    internal static class PefDeterministicGuid
    {
        private const ulong FnvPrime = 0x100000001b3UL;
        private const ulong FirstOffsetBasis = 0xcbf29ce484222325UL;
        private const ulong SecondOffsetBasis = 0x84222325cbf29ce4UL;

        /// <summary>
        /// The GUID for one occurrence.
        /// </summary>
        /// <param name="original">The GUID as the file wrote it, in any case of hex digits.</param>
        /// <param name="fileName">The plain file name the entity is written in.</param>
        /// <param name="path">The location of the entity in the file, such as <c>process.chapters[1]</c>.</param>
        /// <param name="occurrence">The occurrence index, counted from 0 in reading order.</param>
        /// <exception cref="ArgumentNullException">The original, the file name or the path is null.</exception>
        public static Guid Create(string original, string fileName, string path, int occurrence)
        {
            return FromText(InputText(original, fileName, path, occurrence));
        }

        /// <summary>
        /// The GUID for one occurrence that is not in <paramref name="taken"/>. Collisions are hashed again with a counter.
        /// The GUID is not added to <paramref name="taken"/>; the caller does that.
        /// </summary>
        /// <exception cref="ArgumentNullException">A parameter is null.</exception>
        public static Guid CreateUnique(string original, string fileName, string path, int occurrence, ISet<Guid> taken)
        {
            if (taken == null)
            {
                throw new ArgumentNullException(nameof(taken));
            }

            var text = InputText(original, fileName, path, occurrence);
            var guid = FromText(text);
            var counter = 0;
            while (taken.Contains(guid))
            {
                counter++;
                guid = FromText(text + "|" + counter.ToString(CultureInfo.InvariantCulture));
            }

            return guid;
        }

        /// <summary>
        /// The UUIDv8 of a text: the UTF-8 bytes of the text, hashed twice.
        /// </summary>
        internal static Guid FromText(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            var bytes = Encoding.UTF8.GetBytes(text);
            var first = Fnv1a64(bytes, FirstOffsetBasis);
            var second = Fnv1a64(bytes, SecondOffsetBasis);

            var guid = new byte[16];
            for (var i = 0; i < 8; i++)
            {
                guid[i] = (byte)(first >> (8 * i));
                guid[8 + i] = (byte)(second >> (8 * i));
            }

            // Guid(byte[]) stores bytes 6 and 7 little-endian, so the version nibble printed first is the high nibble of byte 7.
            guid[7] = (byte)((guid[7] & 0x0F) | 0x80);
            guid[8] = (byte)((guid[8] & 0x3F) | 0x80);
            return new Guid(guid);
        }

        private static string InputText(string original, string fileName, string path, int occurrence)
        {
            if (original == null)
            {
                throw new ArgumentNullException(nameof(original));
            }

            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            return original + "|" + fileName + "|" + path + "|" + occurrence.ToString(CultureInfo.InvariantCulture);
        }

        private static ulong Fnv1a64(byte[] bytes, ulong offsetBasis)
        {
            unchecked
            {
                var hash = offsetBasis;
                foreach (var value in bytes)
                {
                    hash ^= value;
                    hash *= FnvPrime;
                }

                return hash;
            }
        }
    }
}
