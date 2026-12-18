using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The loaded model of one pef process, keyed by GUID and independent of runtime types (spec sections 4 and 8).
    /// It holds the process, and the definitions that nothing includes (unplaced, section 8.4) per kind. Slugs, forms and
    /// files are not here: they are in <see cref="PefFormRecord"/>.
    ///
    /// Lookup goes through <see cref="BuildIndex"/>, which returns an immutable snapshot. The document keeps no index, so
    /// nothing can be stale: build a new snapshot after an edit. Every walk here is iterative (W11).
    /// </summary>
    internal sealed class PefDocument
    {
        /// <summary>
        /// The placed process, or null when the process is not loaded.
        /// </summary>
        public PefProcess Process { get; set; }

        /// <summary>
        /// Chapters that nothing includes. Each is a root of its own subtree. A runner never runs them.
        /// </summary>
        public List<PefChapter> UnplacedChapters { get; } = new List<PefChapter>();

        /// <summary>
        /// Steps that nothing includes.
        /// </summary>
        public List<PefStep> UnplacedSteps { get; } = new List<PefStep>();

        /// <summary>
        /// Transitions that nothing includes.
        /// </summary>
        public List<PefTransition> UnplacedTransitions { get; } = new List<PefTransition>();

        /// <summary>
        /// Behaviours that nothing includes.
        /// </summary>
        public List<PefBehavior> UnplacedBehaviors { get; } = new List<PefBehavior>();

        /// <summary>
        /// Conditions that nothing includes.
        /// </summary>
        public List<PefCondition> UnplacedConditions { get; } = new List<PefCondition>();

        /// <summary>
        /// The placed tree in tree order (spec section 5.5): the process first, each entity before its children, children in
        /// list order, a step's behaviours before its transitions, a behaviour's child behaviours before its sub-chapters.
        /// Unplaced definitions are not included.
        /// </summary>
        public IEnumerable<PefEntity> EnumerateTreeOrder()
        {
            return Process == null ? Enumerable.Empty<PefEntity>() : Process.EnumerateSubtree();
        }

        /// <summary>
        /// The placed tree in tree order, then the subtrees of the unplaced definitions. The unplaced roots of all kinds form one
        /// sequence in the key order of section 13.4 (requirement W10): entities with a slug first, in byte order of the slug, then
        /// entities without one in order of the lower-case GUID text. The slugs come from <paramref name="form"/>; an entity with
        /// no record counts as having no slug. Inside each subtree the order is tree order.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="form"/> is null.</exception>
        /// <exception cref="InvalidOperationException">An unplaced list holds null.</exception>
        public IEnumerable<PefEntity> EnumerateTreeOrder(PefFormRecord form)
        {
            if (form == null)
            {
                throw new ArgumentNullException(nameof(form));
            }

            return EnumerateTreeOrderWithRecord(form);
        }

        private IEnumerable<PefEntity> EnumerateTreeOrderWithRecord(PefFormRecord form)
        {
            var roots = UnplacedRoots()
                .OrderBy(entity => HasSlug(entity, form) ? 0 : 1)
                .ThenBy(entity => SortText(entity, form), StringComparer.Ordinal)
                .ToList();

            foreach (var entity in EnumerateTreeOrder())
            {
                yield return entity;
            }

            foreach (var root in roots)
            {
                foreach (var entity in root.EnumerateSubtree())
                {
                    yield return entity;
                }
            }
        }

        /// <summary>
        /// An immutable snapshot of every GUID in the document, with its parent and the GUIDs that occur more than once.
        /// Built iteratively in tree order: the process first, then the unplaced roots in list order.
        /// </summary>
        public PefDocumentIndex BuildIndex()
        {
            var entries = new Dictionary<Guid, PefDocumentIndex.Entry>();
            var duplicates = new List<Guid>();
            var seenDuplicate = new HashSet<Guid>();

            var stack = new Stack<KeyValuePair<PefEntity, PefEntity>>();
            var roots = AllRoots();
            for (var i = roots.Count - 1; i >= 0; i--)
            {
                stack.Push(new KeyValuePair<PefEntity, PefEntity>(roots[i], null));
            }

            while (stack.Count > 0)
            {
                var pair = stack.Pop();
                var entity = pair.Key;

                if (entries.ContainsKey(entity.Guid))
                {
                    if (seenDuplicate.Add(entity.Guid))
                    {
                        duplicates.Add(entity.Guid);
                    }
                }
                else
                {
                    entries.Add(entity.Guid, new PefDocumentIndex.Entry(entity, pair.Value));
                }

                var children = new List<PefEntity>(entity.ChildEntities);
                for (var i = children.Count - 1; i >= 0; i--)
                {
                    stack.Push(new KeyValuePair<PefEntity, PefEntity>(children[i], entity));
                }
            }

            return new PefDocumentIndex(entries, duplicates);
        }

        /// <summary>
        /// Removes an entity with its whole subtree, and the form records of the GUIDs that no longer occur in the document. One
        /// operation, so the document and the record cannot drift apart.
        /// Returns the removed entities in tree order. Returns an empty list when the given entity is not in this document (the
        /// same object must be found under its GUID).
        /// </summary>
        /// <exception cref="ArgumentNullException">The entity or the form record is null.</exception>
        /// <exception cref="InvalidOperationException">The entity's GUID occurs more than once in the document: the removal is ambiguous.</exception>
        public IReadOnlyList<PefEntity> RemoveSubtree(PefEntity entity, PefFormRecord form)
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            if (form == null)
            {
                throw new ArgumentNullException(nameof(form));
            }

            var before = BuildIndex();
            if (before.DuplicateGuids.Contains(entity.Guid))
            {
                throw new InvalidOperationException(
                    "The GUID " + entity.Guid.ToString("D") + " occurs more than once in the document; the removal is ambiguous.");
            }

            var found = before.Find(entity.Guid);
            if (!ReferenceEquals(found, entity))
            {
                return new List<PefEntity>();
            }

            var parent = before.Parent(entity.Guid);
            var removed = entity.EnumerateSubtree().ToList();

            if (parent != null)
            {
                parent.RemoveChild(entity.Guid);
            }
            else if (ReferenceEquals(Process, entity))
            {
                Process = null;
            }
            else
            {
                RemoveUnplacedRoot(entity);
            }

            var after = BuildIndex();
            foreach (var removedEntity in removed)
            {
                if (after.Find(removedEntity.Guid) == null)
                {
                    form.Remove(removedEntity.Guid);
                }
            }

            return removed;
        }

        /// <summary>
        /// A deep copy of the whole document with the same GUIDs. Iterative. Changing the copy does not change this document.
        /// </summary>
        public PefDocument Clone()
        {
            var copy = new PefDocument { Process = Process == null ? null : (PefProcess)Process.CloneSubtree() };
            foreach (var chapter in CheckedRoots(UnplacedChapters, nameof(UnplacedChapters)))
            {
                copy.UnplacedChapters.Add((PefChapter)chapter.CloneSubtree());
            }

            foreach (var step in CheckedRoots(UnplacedSteps, nameof(UnplacedSteps)))
            {
                copy.UnplacedSteps.Add((PefStep)step.CloneSubtree());
            }

            foreach (var transition in CheckedRoots(UnplacedTransitions, nameof(UnplacedTransitions)))
            {
                copy.UnplacedTransitions.Add((PefTransition)transition.CloneSubtree());
            }

            foreach (var behavior in CheckedRoots(UnplacedBehaviors, nameof(UnplacedBehaviors)))
            {
                copy.UnplacedBehaviors.Add((PefBehavior)behavior.CloneSubtree());
            }

            foreach (var condition in CheckedRoots(UnplacedConditions, nameof(UnplacedConditions)))
            {
                copy.UnplacedConditions.Add((PefCondition)condition.CloneSubtree());
            }

            return copy;
        }

        /// <summary>
        /// The process (if any) and the unplaced roots in list order, as one list.
        /// </summary>
        private List<PefEntity> AllRoots()
        {
            var roots = new List<PefEntity>();
            if (Process != null)
            {
                roots.Add(Process);
            }

            roots.AddRange(UnplacedRoots());
            return roots;
        }

        private List<PefEntity> UnplacedRoots()
        {
            var roots = new List<PefEntity>();
            roots.AddRange(CheckedRoots(UnplacedChapters, nameof(UnplacedChapters)));
            roots.AddRange(CheckedRoots(UnplacedSteps, nameof(UnplacedSteps)));
            roots.AddRange(CheckedRoots(UnplacedTransitions, nameof(UnplacedTransitions)));
            roots.AddRange(CheckedRoots(UnplacedBehaviors, nameof(UnplacedBehaviors)));
            roots.AddRange(CheckedRoots(UnplacedConditions, nameof(UnplacedConditions)));
            return roots;
        }

        private static IEnumerable<PefEntity> CheckedRoots<T>(List<T> list, string listName) where T : PefEntity
        {
            foreach (var root in list)
            {
                if (root == null)
                {
                    throw new InvalidOperationException("A null entry is in PefDocument." + listName + ".");
                }

                yield return root;
            }
        }

        private void RemoveUnplacedRoot(PefEntity entity)
        {
            RemoveByReference(UnplacedChapters, entity);
            RemoveByReference(UnplacedSteps, entity);
            RemoveByReference(UnplacedTransitions, entity);
            RemoveByReference(UnplacedBehaviors, entity);
            RemoveByReference(UnplacedConditions, entity);
        }

        private static void RemoveByReference<T>(List<T> list, PefEntity entity) where T : PefEntity
        {
            var index = list.FindIndex(candidate => ReferenceEquals(candidate, entity));
            if (index >= 0)
            {
                list.RemoveAt(index);
            }
        }

        private static bool HasSlug(PefEntity entity, PefFormRecord form)
        {
            return form.TryGet(entity.Guid, out var record) && record.Slug != null;
        }

        private static string SortText(PefEntity entity, PefFormRecord form)
        {
            return form.TryGet(entity.Guid, out var record) && record.Slug != null
                ? record.Slug
                : entity.Guid.ToString("D");
        }
    }
}
