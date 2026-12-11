// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System.Collections.Generic;
using VRBuilder.Core.EntityOwners;
using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.Behaviors
{
    /// <summary>
    /// Stands in for a behaviour whose type key the reader has no mapping for, or whose data its type cannot hold (plan 11.2, W31a). It keeps the
    /// type key and the parameters of the file as they are, together with its name and its child behaviours and chapters, so that a save writes
    /// the same type again. It does nothing when it runs: a step that holds one does not start (see <see cref="Step"/>).
    /// </summary>
    internal sealed class FallbackBehavior : Behavior<FallbackBehavior.EntityData>
    {
        /// <summary>
        /// Creates a placeholder for the type key of a file.
        /// </summary>
        /// <param name="typeKey">The type key as the file has it.</param>
        public FallbackBehavior(string typeKey)
        {
            Data.TypeKey = typeKey;
        }

        /// <summary>
        /// The type key of the file, written back unchanged.
        /// </summary>
        public string TypeKey => Data.TypeKey;

        /// <summary>
        /// The parameters of the file: a mapping of the names as the file has them, with entity references resolved to GUIDs.
        /// </summary>
        public PefNode Parameters
        {
            get => Data.Parameters;
            set => Data.Parameters = value;
        }

        /// <summary>
        /// The data of a placeholder behaviour.
        /// </summary>
        public class EntityData : EntityCollectionData<IEntity>, IBehaviorData
        {
            /// <summary>
            /// The type key of the file.
            /// </summary>
            public string TypeKey { get; set; } = "";

            /// <summary>
            /// The parameters of the file.
            /// </summary>
            public PefNode Parameters { get; set; } = PefNode.Mapping();

            /// <summary>
            /// The name of the behaviour as the file has it.
            /// </summary>
            public string Name { get; set; } = "";

            /// <summary>
            /// The child behaviours and chapters the file gives the behaviour, behaviours first.
            /// </summary>
            public List<IEntity> Children { get; set; } = new List<IEntity>();

            /// <inheritdoc />
            public override IEnumerable<IEntity> GetChildren()
            {
                return Children;
            }
        }
    }
}
