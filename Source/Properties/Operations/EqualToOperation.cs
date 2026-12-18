using System;
using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.Properties.Operations
{
    /// <summary>
    /// True if left and right are equal.
    /// </summary>
    [ProcessTypeKey("[VRB]Operations.EqualToFloat", typeof(EqualToOperation<float>))]
    [ProcessTypeKey("[VRB]Operations.EqualToString", typeof(EqualToOperation<string>))]
    [ProcessTypeKey("[VRB]Operations.EqualToBool", typeof(EqualToOperation<bool>))]
    [ProcessTypeKey("[VRB]Operations.EqualToInt", typeof(EqualToOperation<int>))]
    public class EqualToOperation<T> : IOperationCommand<T, bool> where T : IEquatable<T>
    {
        /// <inheritdoc/>
        public bool Execute(T leftOperand, T rightOperand)
        {
            return leftOperand != null && leftOperand.Equals(rightOperand);
        }

        public string ToString(string format, IFormatProvider formatProvider)
        {
            return "==";
        }

        /// <summary>
        /// Constructs concrete types in order for them to be seen by IL2CPP's ahead of time compilation.
        /// </summary>
        private class AOTHelper
        {
            EqualToOperation<float> flt = new EqualToOperation<float>();
            EqualToOperation<string> str = new EqualToOperation<string>();
            EqualToOperation<bool> bln = new EqualToOperation<bool>();
            EqualToOperation<int> num = new EqualToOperation<int>();
        }
    }
}
