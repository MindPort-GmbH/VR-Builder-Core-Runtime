using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// What the form record keeps for one GUID (spec sections 5.4, 8.1 and 13.3): its slug, its form, and, for a definition, the file
    /// it is written in. An in-place entity has no file of its own: the writer uses its parent's. Immutable.
    /// </summary>
    internal sealed class PefFormEntry
    {
        /// <summary>
        /// Creates the entry.
        /// </summary>
        /// <param name="slug">The stored slug, or null when the entity has none (it is written with its <c>id</c>). Never empty.</param>
        /// <param name="form">In place or definition.</param>
        /// <param name="file">The file of a definition: the root or a named part. Must be null for an in-place entity and non-null for a definition.</param>
        /// <exception cref="ArgumentException">The slug is empty, or an in-place entity is given a file.</exception>
        /// <exception cref="ArgumentNullException">A definition is given no file.</exception>
        public PefFormEntry(string slug, PefForm form, PefFileLocation file)
        {
            if (slug != null && slug.Length == 0)
            {
                throw new ArgumentException("A slug is null when there is none, never empty.", nameof(slug));
            }

            if (form == PefForm.InPlace && file != null)
            {
                throw new ArgumentException("An in-place entity has no file of its own; the writer uses its parent's.", nameof(file));
            }

            if (form == PefForm.Definition && file == null)
            {
                throw new ArgumentNullException(nameof(file), "A definition is written in a file: the root or a part.");
            }

            Slug = slug;
            Form = form;
            File = file;
        }

        /// <summary>
        /// The stored slug, or null.
        /// </summary>
        public string Slug { get; }

        /// <summary>
        /// In place or definition.
        /// </summary>
        public PefForm Form { get; }

        /// <summary>
        /// The file of a definition, or null for an in-place entity.
        /// </summary>
        public PefFileLocation File { get; }
    }
}
