using System;
using System.Collections.Generic;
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
        /// Creates a source.
        /// </summary>
        /// <param name="name">A name for reports, for example the full name of the assembly.</param>
        /// <param name="loadTypes">Returns the types of the source. It may throw; a <see cref="System.Reflection.ReflectionTypeLoadException"/> keeps its loadable types.</param>
        public ProcessTypeSource(string name, Func<IEnumerable<Type>> loadTypes)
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
        /// A source for every type of an assembly.
        /// </summary>
        public static ProcessTypeSource FromAssembly(Assembly assembly)
        {
            if (assembly == null)
            {
                throw new ArgumentNullException(nameof(assembly));
            }

            return new ProcessTypeSource(assembly.FullName, assembly.GetTypes);
        }
    }
}
