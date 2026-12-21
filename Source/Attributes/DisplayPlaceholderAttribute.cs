using System;

namespace VRBuilder.Core.Attributes
{
    /// <summary>
    /// Sets the text shown when a supporting process inspector field has no value.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    public sealed class DisplayPlaceholderAttribute : Attribute
    {
        /// <summary>The text to show when the field is empty.</summary>
        public string Placeholder { get; }

        /// <summary>Creates an empty-field prompt for a process data member.</summary>
        public DisplayPlaceholderAttribute(string placeholder)
        {
            Placeholder = placeholder;
        }
    }
}
