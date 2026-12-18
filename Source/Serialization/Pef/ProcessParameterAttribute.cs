using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Declares the frozen parameter name (spec section 11.3) of a data member of a behaviour or condition. The name is PascalCase and
    /// does not follow the C# member name: it is the key written under <c>params</c>.
    /// The constructor never throws, so reading attributes always works. The mapper, which uses the name, checks
    /// <see cref="IsWellFormed"/> and refuses a malformed name.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
    public sealed class ProcessParameterAttribute : Attribute
    {
        /// <summary>
        /// Declares the parameter name of a data member.
        /// </summary>
        /// <param name="name">The parameter name, for example <c>Duration</c>. May be malformed; see <see cref="IsWellFormed"/>.</param>
        public ProcessParameterAttribute(string name)
        {
            Name = name;
        }

        /// <summary>
        /// The parameter name, as written. It may not be PascalCase.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// True when <see cref="Name"/> is PascalCase: an ASCII capital, then ASCII letters or digits (spec section 11.3).
        /// </summary>
        public bool IsWellFormed
        {
            get { return PefTypeKeyGrammar.IsParameterName(Name); }
        }
    }
}
