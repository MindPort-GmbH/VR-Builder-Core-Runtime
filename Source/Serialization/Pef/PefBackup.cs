using System;
using System.Collections.Generic;
using System.Globalization;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// What a save that has loaded a mechanics file lossily does about the backup (spec section 14.3).
    /// </summary>
    internal enum PefBackupAction
    {
        /// <summary>The file is not a mechanics file (<c>Name.mech.yaml</c>), so it is never backed up.</summary>
        NotMechanics,

        /// <summary>The newest backup already has the same bytes as the file; no copy is made.</summary>
        SameAsNewest,

        /// <summary>A copy is made under <see cref="PefBackupDecision.NewName"/>.</summary>
        Copy,

        /// <summary>The highest number is already <see cref="int.MaxValue"/>; no further name exists, so no copy is made and nothing is overwritten.</summary>
        NoNumberLeft
    }

    /// <summary>
    /// The decision of <see cref="PefBackup.Decide"/>.
    /// </summary>
    internal sealed class PefBackupDecision
    {
        /// <summary>
        /// Creates the decision.
        /// </summary>
        internal PefBackupDecision(PefBackupAction action, string newestName, string newName)
        {
            Action = action;
            NewestName = newestName;
            NewName = newName;
        }

        /// <summary>
        /// What to do.
        /// </summary>
        public PefBackupAction Action { get; }

        /// <summary>
        /// The backup with the highest number in the folder, or null when there is none.
        /// </summary>
        public string NewestName { get; }

        /// <summary>
        /// The name of the copy to make, for <see cref="PefBackupAction.Copy"/>; otherwise null.
        /// </summary>
        public string NewName { get; }
    }

    /// <summary>
    /// The naming of backups of mechanics files (spec section 14.3): <c>Name.mech.yaml.bakN</c>, with N one above the highest
    /// existing number, so a backup is never replaced and the highest number is the newest. The decision is pure; the copy itself
    /// is made by the caller.
    /// </summary>
    internal static class PefBackup
    {
        private const string MechanicsSuffix = ".mech.yaml";
        private const string BackupMarker = ".bak";

        /// <summary>
        /// Decides whether a backup of <paramref name="fileName"/> is needed and under which name.
        /// Precondition: the result names one file. Another tool may create the same name first; the caller must then list the
        /// folder again and call this once more, and must never overwrite an existing name (spec 14.3).
        /// </summary>
        /// <param name="fileName">The plain file name of the mechanics file, such as <c>Gym.mech.yaml</c>.</param>
        /// <param name="folderNames">The plain names in the file's folder. Names that are not backups of this file are ignored.</param>
        /// <param name="newestHasSameBytes">Called once, with the newest backup's name, and only when there is one. It returns whether
        /// that backup holds the same bytes as the file.</param>
        public static PefBackupDecision Decide(string fileName, IEnumerable<string> folderNames, Func<string, bool> newestHasSameBytes)
        {
            if (folderNames == null)
            {
                throw new ArgumentNullException(nameof(folderNames));
            }

            if (newestHasSameBytes == null)
            {
                throw new ArgumentNullException(nameof(newestHasSameBytes));
            }

            if (!IsMechanicsFileName(fileName))
            {
                return new PefBackupDecision(PefBackupAction.NotMechanics, null, null);
            }

            string newestName = null;
            var highest = 0;
            foreach (var name in folderNames)
            {
                if (name != null && IsBackupOf(fileName, name, out var number) && number > highest)
                {
                    highest = number;
                    newestName = name;
                }
            }

            if (newestName != null && newestHasSameBytes(newestName))
            {
                return new PefBackupDecision(PefBackupAction.SameAsNewest, newestName, null);
            }

            if (highest == int.MaxValue)
            {
                return new PefBackupDecision(PefBackupAction.NoNumberLeft, newestName, null);
            }

            var newName = fileName + BackupMarker + (highest + 1).ToString(CultureInfo.InvariantCulture);
            return new PefBackupDecision(PefBackupAction.Copy, newestName, newName);
        }

        /// <summary>
        /// True when <paramref name="candidate"/> is a backup of <paramref name="fileName"/>: the file's name, <c>.bak</c>, then a
        /// number written without a sign and without leading zeros, and above zero. The match ignores case, as Windows does.
        /// </summary>
        public static bool IsBackupOf(string fileName, string candidate, out int number)
        {
            number = 0;
            if (fileName == null || candidate == null)
            {
                return false;
            }

            var prefix = fileName + BackupMarker;
            if (candidate.Length <= prefix.Length || !candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var digits = candidate.Substring(prefix.Length);
            if (digits[0] == '0')
            {
                return false;
            }

            foreach (var c in digits)
            {
                if (c < '0' || c > '9')
                {
                    return false;
                }
            }

            return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0;
        }

        private static bool IsMechanicsFileName(string fileName)
        {
            if (string.IsNullOrEmpty(fileName) || fileName.IndexOfAny(new[] { '/', '\\' }) >= 0)
            {
                return false;
            }

            if (!fileName.EndsWith(MechanicsSuffix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return fileName.Length > MechanicsSuffix.Length;
        }
    }
}
