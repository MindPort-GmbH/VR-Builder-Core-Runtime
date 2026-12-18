// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.Conditions
{
    /// <summary>
    /// Stands in for a condition whose type key the reader has no mapping for, or whose data its type cannot hold (plan 11.2, W31a). It keeps the
    /// type key and the parameters of the file as they are, so that a save writes the same type again. It never completes, and a step that holds
    /// one does not start (see <see cref="Step"/>).
    /// </summary>
    internal sealed class FallbackCondition : Condition<FallbackCondition.EntityData>
    {
        /// <summary>
        /// Creates a placeholder for the type key of a file.
        /// </summary>
        /// <param name="typeKey">The type key as the file has it.</param>
        public FallbackCondition(string typeKey)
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
        /// The data of a placeholder condition.
        /// </summary>
        public class EntityData : IConditionData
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
            /// The name of the condition as the file has it.
            /// </summary>
            public string Name { get; set; } = "";

            /// <inheritdoc />
            public bool IsCompleted { get; set; }

            /// <inheritdoc />
            public Metadata Metadata { get; set; }
        }
    }
}
