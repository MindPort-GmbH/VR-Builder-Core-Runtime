using System;
using System.Collections.Generic;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A placed chapter as the layout sees it: its steps in order and its effective start step. The start step is
    /// <c>startStep</c> when it names one of the steps, otherwise the first step (spec section 12.1).
    /// </summary>
    internal sealed class PefLayoutChapter
    {
        /// <summary>
        /// Creates the chapter's view.
        /// </summary>
        public PefLayoutChapter(Guid chapter, Guid? start, IReadOnlyList<PefStep> steps)
        {
            Chapter = chapter;
            Start = start;
            Steps = steps;
        }

        /// <summary>
        /// The chapter's GUID.
        /// </summary>
        public Guid Chapter { get; }

        /// <summary>
        /// The effective start step, or null for a chapter without steps.
        /// </summary>
        public Guid? Start { get; }

        /// <summary>
        /// The steps of the chapter in file order.
        /// </summary>
        public IReadOnlyList<PefStep> Steps { get; }
    }

    /// <summary>
    /// The placed top-level and nested chapters of a loaded process, for the shared layout.
    /// </summary>
    internal static class PefLayoutScope
    {
        /// <summary>
        /// The placed chapters of the process, in tree order. Unplaced definitions have no layout. Empty when there is no process.
        /// </summary>
        public static IReadOnlyList<PefLayoutChapter> Of(PefDocument document)
        {
            var result = new List<PefLayoutChapter>();
            if (document == null)
            {
                return result;
            }

            foreach (var chapter in document.EnumerateTreeOrder().OfType<PefChapter>())
            {
                var steps = chapter.Steps.ToList();
                Guid? start = null;
                if (chapter.StartStep.HasValue && steps.Any(step => step.Guid == chapter.StartStep.Value))
                {
                    start = chapter.StartStep.Value;
                }
                else if (steps.Count > 0)
                {
                    start = steps[0].Guid;
                }

                result.Add(new PefLayoutChapter(chapter.Guid, start, steps));
            }

            return result;
        }
    }

    /// <summary>
    /// The key a layout or user entry writes for an entity, and the order of entries (spec sections 12.1, 13.4): entries with a
    /// slug first in byte order of the slug, then entries with an id in order of the lower-case GUID.
    /// </summary>
    internal static class PefLayoutKeys
    {
        /// <summary>
        /// The slug of the entity when the form records one, otherwise the lower-case GUID. The second value is true for a slug.
        /// </summary>
        public static string KeyOf(PefFormRecord form, Guid guid, out bool isSlug)
        {
            if (form != null && form.TryGet(guid, out var entry) && entry.Slug != null)
            {
                isSlug = true;
                return entry.Slug;
            }

            isSlug = false;
            return guid.ToString("D");
        }

        /// <summary>
        /// Orders two keys: slugs before GUIDs, slugs in byte order (they are ASCII), GUIDs in lower-case text order.
        /// </summary>
        public static int Compare(string left, string right)
        {
            var leftGuid = PefKeyGrammar.IsGuidShape(left);
            var rightGuid = PefKeyGrammar.IsGuidShape(right);
            if (leftGuid != rightGuid)
            {
                return leftGuid ? 1 : -1;
            }

            return string.CompareOrdinal(left, right);
        }
    }

    /// <summary>
    /// Reads the key of one entry of a layout or user file (spec section 12.1): a <c>slug</c> or an <c>id</c>, as the
    /// mechanics name the entity. Both keys name the same entity: the id is then ignored with <c>SlugAndId</c>.
    /// </summary>
    internal static class PefEntryKeys
    {
        /// <summary>
        /// The outcome of reading an entry's key.
        /// </summary>
        public enum Outcome
        {
            /// <summary>The key names a target entity.</summary>
            Named,

            /// <summary>The key is well formed but names no target entity.</summary>
            Stale,

            /// <summary>The key is missing or malformed; the error is already reported and the entry is dropped.</summary>
            Dropped
        }

        /// <summary>
        /// Reads the key of an entry. Errors are reported as <c>Missing</c>, <c>WrongType</c>, <c>BadSlug</c>, <c>BadGuid</c> or
        /// <c>SlugAndId</c>. A key that is well formed but names nothing that <paramref name="isTarget"/> accepts is
        /// <see cref="Outcome.Stale"/>; the caller decides whether to report it.
        /// </summary>
        /// <param name="entry">The entry, a mapping.</param>
        /// <param name="fileName">The file the entry is in.</param>
        /// <param name="path">The path of the entry.</param>
        /// <param name="slugs">Every slug of the process, mapped to its GUID.</param>
        /// <param name="isTarget">Whether a GUID names an entity the entry may refer to.</param>
        /// <param name="diagnostics">The list the diagnostics go to.</param>
        /// <param name="guid">The GUID named, for <see cref="Outcome.Named"/> and <see cref="Outcome.Stale"/>.</param>
        public static Outcome Read(
            PefNode entry,
            string fileName,
            string path,
            IReadOnlyDictionary<string, Guid> slugs,
            Func<Guid, bool> isTarget,
            List<PefDiagnostic> diagnostics,
            out Guid guid)
        {
            guid = Guid.Empty;
            var hasSlug = entry.TryGet("slug", out var slug);
            var hasId = entry.TryGet("id", out var id);

            if (hasSlug && hasId)
            {
                PefFileDiagnostics.Add(
                    diagnostics,
                    PefDiagnosticKind.SlugAndId,
                    fileName,
                    path,
                    "The entry has both a slug and an id; the id is ignored.",
                    entry);
            }

            if (hasSlug)
            {
                var slugPath = PefPath.Key(path, "slug");
                if (slug.Kind != PefNodeKind.Text)
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.WrongType, fileName, slugPath, "The slug is not text.", slug);
                    return Outcome.Dropped;
                }

                if (!PefKeyGrammar.IsSlug(slug.AsText))
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.BadSlug, fileName, path, "'" + slug.AsText + "' is not a slug.", slug);
                    return Outcome.Dropped;
                }

                if (!slugs.TryGetValue(slug.AsText, out guid) || !isTarget(guid))
                {
                    guid = Guid.Empty;
                    return Outcome.Stale;
                }

                return Outcome.Named;
            }

            if (hasId)
            {
                var idPath = PefPath.Key(path, "id");
                if (id.Kind != PefNodeKind.Text)
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.WrongType, fileName, idPath, "The id is not text.", id);
                    return Outcome.Dropped;
                }

                if (!PefKeyGrammar.TryParseGuid(id.AsText, out guid))
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.BadGuid, fileName, path, "'" + id.AsText + "' is not a GUID.", id);
                    return Outcome.Dropped;
                }

                if (!isTarget(guid))
                {
                    return Outcome.Stale;
                }

                return Outcome.Named;
            }

            PefFileDiagnostics.Add(
                diagnostics,
                PefDiagnosticKind.Missing,
                fileName,
                path,
                "The entry names no entity: it needs a slug or an id.",
                entry);
            return Outcome.Dropped;
        }
    }
}
