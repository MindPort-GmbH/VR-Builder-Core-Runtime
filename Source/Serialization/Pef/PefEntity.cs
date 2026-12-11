using System;
using System.Collections;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// An entity of a pef process (spec section 4.1): process, chapter, step, transition, behaviour or condition.
    /// Every entity has a GUID; Guid.Empty is an ordinary key. The tree is the only record of containment, so an entity has no
    /// parent link: use <see cref="PefDocument.BuildIndex"/> to find a parent.
    ///
    /// No method of this class recurses over the depth of the tree (spec section 17 has no entity-depth cap, W11). Walks use
    /// explicit stacks and take time linear in the number of entities.
    /// </summary>
    internal abstract class PefEntity
    {
        /// <summary>
        /// Creates the entity with its GUID.
        /// </summary>
        protected PefEntity(Guid guid)
        {
            Guid = guid;
        }

        /// <summary>
        /// The entity's GUID. Written in lower case in files.
        /// </summary>
        public Guid Guid { get; }

        /// <summary>
        /// The child lists of this entity, in tree order (a step's behaviours before its transitions, a behaviour's child
        /// behaviours before its sub-chapters). Each is the entity's own list, so changes to it change the tree.
        /// </summary>
        internal abstract IReadOnlyList<IList> ChildLists { get; }

        /// <summary>
        /// A copy of this entity's own fields with empty child lists. Used by the iterative clone only.
        /// </summary>
        internal abstract PefEntity CopyWithoutChildren();

        /// <summary>
        /// The direct children, in tree order. Throws <see cref="InvalidOperationException"/> when a child list holds null.
        /// </summary>
        public IEnumerable<PefEntity> ChildEntities
        {
            get
            {
                foreach (var list in ChildLists)
                {
                    foreach (var item in list)
                    {
                        yield return AsChild(item, this);
                    }
                }
            }
        }

        /// <summary>
        /// This entity followed by all its descendants, in tree order (spec section 5.5). Iterative.
        /// </summary>
        public IEnumerable<PefEntity> EnumerateSubtree()
        {
            var stack = new Stack<PefEntity>();
            stack.Push(this);

            while (stack.Count > 0)
            {
                var entity = stack.Pop();
                yield return entity;

                var children = new List<PefEntity>(entity.ChildEntities);
                for (var i = children.Count - 1; i >= 0; i--)
                {
                    stack.Push(children[i]);
                }
            }
        }

        /// <summary>
        /// Removes the direct child with the GUID from this entity's own lists. Returns false when no direct child has it.
        /// </summary>
        public bool RemoveChild(Guid guid)
        {
            foreach (var list in ChildLists)
            {
                for (var i = 0; i < list.Count; i++)
                {
                    if (AsChild(list[i], this).Guid == guid)
                    {
                        list.RemoveAt(i);
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// A deep copy of this entity and its whole subtree, with the same GUIDs. Iterative. The copy shares no list or node with
        /// this entity.
        /// </summary>
        public PefEntity CloneSubtree()
        {
            var root = CopyWithoutChildren();
            var pending = new Stack<KeyValuePair<PefEntity, PefEntity>>();
            pending.Push(new KeyValuePair<PefEntity, PefEntity>(this, root));

            while (pending.Count > 0)
            {
                var pair = pending.Pop();
                var sourceLists = pair.Key.ChildLists;
                var copyLists = pair.Value.ChildLists;

                for (var listIndex = 0; listIndex < sourceLists.Count; listIndex++)
                {
                    foreach (var item in sourceLists[listIndex])
                    {
                        var child = AsChild(item, pair.Key);
                        var childCopy = child.CopyWithoutChildren();
                        copyLists[listIndex].Add(childCopy);
                        pending.Push(new KeyValuePair<PefEntity, PefEntity>(child, childCopy));
                    }
                }
            }

            return root;
        }

        /// <summary>
        /// Checks one child list entry and returns it as an entity. A null entry is refused with a message that names the parent.
        /// </summary>
        internal static PefEntity AsChild(object item, PefEntity parent)
        {
            if (item == null)
            {
                throw new InvalidOperationException(
                    "A null entry is in the children of " + parent.GetType().Name + " " + parent.Guid.ToString("D") + ".");
            }

            return (PefEntity)item;
        }
    }
}
