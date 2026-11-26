using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting;
using VRBuilder.Core.Cloning;
using VRBuilder.Core.Properties;
using VRBuilder.Core.SceneObjects;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Keeps the generic instantiations that the pef converters create by reflection (<c>MakeGenericType</c>, constructors found by
    /// <c>GetConstructor</c>) in IL2CPP builds. IL2CPP only generates code for generic types it sees statically, and managed stripping
    /// removes what is not referenced. <see cref="Keep"/> references each instantiation the catalogue uses, and the attribute keeps the
    /// method. It is never called; it exists only for the linker and the AOT compiler.
    /// </summary>
    internal static class PefRuntimeAotAnchors
    {
        /// <summary>
        /// References every generic instantiation the converters create at run time.
        /// </summary>
        [Preserve]
        public static object[] Keep()
        {
            return new object[]
            {
                new List<bool>(), new List<int>(), new List<long>(), new List<float>(), new List<double>(), new List<string>(),
                new List<Guid>(), new List<Vector2>(), new List<Vector3>(), new List<Vector4>(), new List<Color>(),
                new List<AnimationCurve>(), new List<List<bool>>(), new List<List<int>>(), new List<List<float>>(),
                new Dictionary<string, bool>(), new Dictionary<string, int>(), new Dictionary<string, float>(),
                new Dictionary<string, string>(), new Dictionary<string, List<bool>>(), new Dictionary<string, List<string>>(),
                new List<IChapter>(), new List<IStep>(),
                new EntityReference<IChapter>(Guid.Empty), new EntityReference<IStep>(Guid.Empty),
                // The converters call the IEnumerable<Guid> constructor by reflection, so it is referenced here, not only the default one.
                new SingleSceneObjectReference(Array.Empty<Guid>()), new MultipleSceneObjectReference(Array.Empty<Guid>()),
                new SingleScenePropertyReference<IDataProperty<float>>(Array.Empty<Guid>()),
                new MultipleScenePropertyReference<IDataProperty<bool>>(Array.Empty<Guid>()),
            };
        }
    }
}
