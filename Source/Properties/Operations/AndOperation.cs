using System;
using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.Properties.Operations
{
    /// <summary>
    /// "And" boolean operation.
    /// </summary>
    [ProcessTypeKey("[VRB]Operations.And")]
    public class AndOperation : IOperationCommand<bool, bool>
    {
        /// <inheritdoc/>
        public bool Execute(bool leftOperand, bool rightOperand)
        {
            return leftOperand && rightOperand;
        }

        public string ToString(string format, IFormatProvider formatProvider)
        {
            return "&&";
        }
    }
}
