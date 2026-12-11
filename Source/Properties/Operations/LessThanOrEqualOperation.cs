using System;
using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.Properties.Operations
{
    /// <summary>
    /// True if left <= right.
    /// </summary>
    [ProcessTypeKey("[VRB]Operations.LessThanOrEqualFloat", typeof(LessThanOrEqualOperation<float>))]
    [ProcessTypeKey("[VRB]Operations.LessThanOrEqualString", typeof(LessThanOrEqualOperation<string>))]
    [ProcessTypeKey("[VRB]Operations.LessThanOrEqualBool", typeof(LessThanOrEqualOperation<bool>))]
    [ProcessTypeKey("[VRB]Operations.LessThanOrEqualInt", typeof(LessThanOrEqualOperation<int>))]
    public class LessThanOrEqualOperation<T> : IOperationCommand<T, bool> where T : IComparable<T>
    {
        /// <inheritdoc/>
        public bool Execute(T leftOperand, T rightOperand)
        {
            return leftOperand != null && leftOperand.CompareTo(rightOperand) <= 0;
        }

        public string ToString(string format, IFormatProvider formatProvider)
        {
            return "<=";
        }

        /// <summary>
        /// Constructs concrete types in order for them to be seen by IL2CPP's ahead of time compilation.
        /// </summary>
        private class AOTHelper
        {
            LessThanOrEqualOperation<float> flt = new LessThanOrEqualOperation<float>();
            LessThanOrEqualOperation<string> str = new LessThanOrEqualOperation<string>();
            LessThanOrEqualOperation<bool> bln = new LessThanOrEqualOperation<bool>();
            LessThanOrEqualOperation<int> num = new LessThanOrEqualOperation<int>();
        }
    }
}
