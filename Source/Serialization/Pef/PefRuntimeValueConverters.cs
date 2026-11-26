using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The converters for types of the engine and of the process model: vectors, colors, curves, scene references, entities and entity
    /// references. They need Unity types and the process model, so they are kept out of the pure part of pef.
    /// </summary>
    internal static class PefRuntimeValueConverters
    {
        /// <summary>
        /// The converters to pass to <see cref="PefValueConverters.Standard"/>.
        /// </summary>
        public static IEnumerable<IPefValueConverter> All()
        {
            return new IPefValueConverter[]
            {
                new PefRuntimeVectorValueConverter(),
                new PefRuntimeColorValueConverter(),
                new PefRuntimeCurveValueConverter(),
                new PefRuntimeSceneReferenceValueConverter(),
                new PefRuntimeEntityReferenceValueConverter(),
                new PefRuntimeEntityValueConverter(),
            };
        }
    }
}
