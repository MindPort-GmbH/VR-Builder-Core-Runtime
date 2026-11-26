using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Reads a whole process: the root and the parts it lists (spec sections 9 and 14.1). It joins the files: parts are loaded, slugs and
    /// GUIDs are checked across the files (W15, W16), the process is chosen, includes are resolved (8.2), and the document and its
    /// form record are built. It does I/O only through <c>loadPart</c>.
    ///
    /// A missing, unreadable or badly named part counts as empty and stays listed. In strict mode any error gives no document; in
    /// lenient mode the recovered document is given (spec section 14.2 and requirement W17).
    /// </summary>
    internal static class PefProcessReader
    {
        /// <summary>
        /// Reads the process whose root is <paramref name="rootBytes"/>.
        /// </summary>
        /// <param name="rootFileName">The plain file name of the root. Not empty.</param>
        /// <param name="rootBytes">The bytes of the root.</param>
        /// <param name="loadPart">Returns the bytes of a listed part by its plain file name, or null (or throws) when it is missing or unreadable.</param>
        /// <param name="mode">Strict or lenient.</param>
        /// <exception cref="ArgumentNullException">A parameter that must not be null is null.</exception>
        /// <exception cref="ArgumentException">The root file name is empty, or the mode is not a mode.</exception>
        public static PefReadResult Read(string rootFileName, byte[] rootBytes, Func<string, byte[]> loadPart, PefReadMode mode)
        {
            return ReadJoined(rootFileName, rootBytes, loadPart, mode).Result;
        }

        /// <summary>
        /// The same read, with the join's entries and include sites for the reference step (task 2.4).
        /// </summary>
        internal static PefJoinResult ReadJoined(string rootFileName, byte[] rootBytes, Func<string, byte[]> loadPart, PefReadMode mode)
        {
            if (rootFileName == null)
            {
                throw new ArgumentNullException(nameof(rootFileName));
            }

            if (rootFileName.Length == 0)
            {
                throw new ArgumentException("The root file name is empty.", nameof(rootFileName));
            }

            if (rootBytes == null)
            {
                throw new ArgumentNullException(nameof(rootBytes));
            }

            if (loadPart == null)
            {
                throw new ArgumentNullException(nameof(loadPart));
            }

            if (!Enum.IsDefined(typeof(PefReadMode), mode))
            {
                throw new ArgumentException("The mode is not a read mode.", nameof(mode));
            }

            return new PefJoinState(rootFileName, mode).Run(rootBytes, loadPart);
        }
    }
}
