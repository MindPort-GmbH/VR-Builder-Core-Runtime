using System;
using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.Properties.Operations
{
    /// <summary>
    /// "Or" boolean operation.
    /// </summary>
    [ProcessTypeKey("[VRB]Operations.Or")]
    public class OrOperation : IOperationCommand<bool, bool>
    {
        /// <inheritdoc/>
        public bool Execute(bool leftOperand, bool rightOperand)
        {
            return leftOperand || rightOperand;
        }

        public string ToString(string format, IFormatProvider formatProvider)
        {
            return "||";
        }
    }
}
