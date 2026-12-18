using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Finds a process entity by its GUID. An entity reference in a parameter is written as the GUID (spec 6.2), and the converter needs
    /// the entity object to read it back.
    /// </summary>
    internal interface IPefEntityLookup
    {
        /// <summary>
        /// Finds the entity with the given GUID.
        /// </summary>
        /// <param name="id">The entity GUID.</param>
        /// <param name="declaredType">The type the member declares, for example <c>IChapter</c>.</param>
        /// <param name="entity">The entity when found.</param>
        /// <returns>True when the process holds such an entity.</returns>
        bool TryGetEntity(Guid id, Type declaredType, out object entity);
    }
}
