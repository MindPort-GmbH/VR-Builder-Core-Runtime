using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Declares the type key (spec section 11.1) of a behaviour or condition. The key is a declared name, not where the code lives.
    /// A non-generic type carries one attribute without <see cref="ClosedType"/>. An open generic type carries one attribute per closed
    /// type it supports, each with that closed type, for example <c>typeof(SetValueBehavior&lt;float&gt;)</c>. Unity types as closed
    /// type arguments are named on the open generic, so the key does not need a Unity type in its own attribute.
    /// The constructor never throws, so reading attributes (VR Builder's editor drawers do this untyped) always works. A malformed key
    /// is reported by <see cref="ProcessTypeRegistry"/> by name, and the save is refused there.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class ProcessTypeKeyAttribute : Attribute
    {
        /// <summary>
        /// Declares the type key of a non-generic type, or of one closed type of an open generic type.
        /// </summary>
        /// <param name="key">The full type key, for example <c>[VRB]Behaviors.MoveObject</c>. May be malformed; see <see cref="IsWellFormed"/>.</param>
        /// <param name="closedType">The closed constructed type this key names. Null for a non-generic type.</param>
        public ProcessTypeKeyAttribute(string key, Type closedType = null)
        {
            Key = key;
            ClosedType = closedType;
        }

        /// <summary>
        /// The declared type key, as written. It may not match the grammar of section 11.1.
        /// </summary>
        public string Key { get; }

        /// <summary>
        /// The closed constructed type this key names, or null for a non-generic type.
        /// </summary>
        public Type ClosedType { get; }

        /// <summary>
        /// True when <see cref="Key"/> matches the grammar of section 11.1: <c>[tag]Segment.Segment...</c>.
        /// </summary>
        public bool IsWellFormed
        {
            get { return PefTypeKeyGrammar.IsTypeKey(Key); }
        }
    }
}
