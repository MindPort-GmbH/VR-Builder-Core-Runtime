using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A named source of types for <see cref="ProcessTypeRegistry.FromTypeSources"/>. Usually an assembly (see
    /// <see cref="FromAssembly"/>). The loader may fail; the registry then lists the source as skipped with the reason.
    /// </summary>
    public sealed class ProcessTypeSource
    {
        /// <summary>
        /// Creates a source. Its types are core or not by the default test of their assembly (a VR Builder product assembly that is not a test assembly).
        /// </summary>
        /// <param name="name">A name for reports, for example the full name of the assembly.</param>
        /// <param name="loadTypes">Returns the types of the source. It may throw; a <see cref="System.Reflection.ReflectionTypeLoadException"/> keeps its loadable types.</param>
        public ProcessTypeSource(string name, Func<IEnumerable<Type>> loadTypes) : this(name, loadTypes, null)
        {
        }

        /// <summary>
        /// Creates a source whose types are classified as core or not by the given test instead of by their assembly. A tolerant registry uses the
        /// classification when a key is declared by several types (plan W48a).
        /// </summary>
        /// <param name="name">A name for reports.</param>
        /// <param name="loadTypes">Returns the types of the source. It may throw; a <see cref="System.Reflection.ReflectionTypeLoadException"/> keeps its loadable types.</param>
        /// <param name="isCoreType">Tells whether a type of this source is a core type. Null means the default test.</param>
        public ProcessTypeSource(string name, Func<IEnumerable<Type>> loadTypes, Func<Type, bool> isCoreType)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (loadTypes == null)
            {
                throw new ArgumentNullException(nameof(loadTypes));
            }

            Name = name;
            LoadTypes = loadTypes;
            CoreTest = isCoreType;
        }

        /// <summary>
        /// The name for reports.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Returns the types of the source.
        /// </summary>
        public Func<IEnumerable<Type>> LoadTypes { get; }

        /// <summary>
        /// The core test of this source, or null for the default test of each type's assembly.
        /// </summary>
        public Func<Type, bool> CoreTest { get; }

        /// <summary>
        /// A source for every type of an assembly.
        /// </summary>
        /// <param name="assembly">The assembly to enumerate.</param>
        /// <returns>A source that loads the assembly's types.</returns>
        public static ProcessTypeSource FromAssembly(Assembly assembly)
        {
            if (assembly == null)
            {
                throw new ArgumentNullException(nameof(assembly));
            }

            return new ProcessTypeSource(assembly.FullName, assembly.GetTypes);
        }

        /// <summary>
        /// The default core test (plan W48a): a type of a VR Builder product assembly, that is an assembly whose name starts with <c>VRBuilder.</c>
        /// and which does not reference a test framework. A type of a test assembly is never core. An assembly whose references cannot be read is not core.
        /// </summary>
        internal static bool IsCoreType(Type type)
        {
            try
            {
                Assembly assembly = type.Assembly;
                string name = assembly.GetName().Name;
                if (name == null || !name.StartsWith("VRBuilder.", StringComparison.Ordinal))
                {
                    return false;
                }

                return !assembly.GetReferencedAssemblies()
                    .Any(reference => reference.Name == "nunit.framework" || reference.Name == "UnityEngine.TestRunner");
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
