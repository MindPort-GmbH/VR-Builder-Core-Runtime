using System;
using UnityEngine;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts <c>AnimationCurve</c> (spec 11.3). A curve equal to the default linear curve (<c>AnimationCurve.Linear(0, 0, 1, 1)</c>,
    /// with the same wrap modes) is written as <c>Linear</c>. Any other curve is a list of <c>{ T, V, In, Out }</c> keys. The form holds no
    /// key weights, no wrap modes other than the default, and no infinite tangents (plan R18). Each of these is reported as lossy: the
    /// weights and wrap modes are dropped, and an infinite tangent is written as 0. A NaN number is refused.
    /// </summary>
    internal sealed class PefRuntimeCurveValueConverter : IPefValueConverter
    {
        private const string LinearText = "Linear";

        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            return declaredType == typeof(AnimationCurve);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            var curve = (AnimationCurve)value;
            var reference = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            if (IsSameCurve(curve, reference))
            {
                return PefNode.Text(LinearText);
            }

            var keys = curve.keys;
            var sequence = PefNode.Sequence();
            var infiniteTangent = false;
            var weights = false;
            for (var i = 0; i < keys.Length; i++)
            {
                var key = keys[i];
                var keyPath = path + "[" + i + "]";
                var entry = PefNode.Mapping();
                entry.Add("T", PefValueConverters.FloatNode(key.time, keyPath + ".T"));
                entry.Add("V", PefValueConverters.FloatNode(key.value, keyPath + ".V"));
                entry.Add("In", Tangent(key.inTangent, keyPath + ".In", ref infiniteTangent));
                entry.Add("Out", Tangent(key.outTangent, keyPath + ".Out", ref infiniteTangent));
                weights |= key.weightedMode != WeightedMode.None;
                sequence.Add(entry);
            }

            if (weights)
            {
                context.ReportLossy("Key weights are not stored in this form and are dropped.", path);
            }

            if (infiniteTangent)
            {
                context.ReportLossy("An infinite tangent is not stored in this form and is written as 0.", path);
            }

            if (curve.preWrapMode != reference.preWrapMode || curve.postWrapMode != reference.postWrapMode)
            {
                context.ReportLossy("Wrap modes are not stored in this form and are dropped.", path);
            }

            return sequence;
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            if (node.Kind == PefNodeKind.Text)
            {
                if (node.AsText != LinearText)
                {
                    throw new PefValueException(
                        PefValueErrorKind.WrongKind, path, "the curve '" + node.AsText + "' is not Linear, and a curve is Linear or a list of keys.");
                }

                return AnimationCurve.Linear(0f, 0f, 1f, 1f);
            }

            PefValueConverters.Require(node, PefNodeKind.Sequence, path, "Linear or a list of keys");
            var keys = new Keyframe[node.Count];
            for (var i = 0; i < node.Count; i++)
            {
                var entry = node.Items[i];
                var keyPath = path + "[" + i + "]";
                PefValueConverters.Require(entry, PefNodeKind.Mapping, keyPath, "a key with T, V, In and Out");
                if (entry.Count != 4
                    || !entry.TryGet("T", out var time)
                    || !entry.TryGet("V", out var value)
                    || !entry.TryGet("In", out var inTangent)
                    || !entry.TryGet("Out", out var outTangent))
                {
                    throw new PefValueException(PefValueErrorKind.WrongKind, keyPath, "a key needs exactly the keys T, V, In and Out.");
                }

                keys[i] = new Keyframe(
                    PefValueConverters.ReadFloat(time, keyPath + ".T"),
                    PefValueConverters.ReadFloat(value, keyPath + ".V"),
                    PefValueConverters.ReadFloat(inTangent, keyPath + ".In"),
                    PefValueConverters.ReadFloat(outTangent, keyPath + ".Out"));
            }

            return new AnimationCurve(keys);
        }

        private static PefNode Tangent(float tangent, string path, ref bool infiniteTangent)
        {
            if (float.IsInfinity(tangent))
            {
                infiniteTangent = true;
                return PefValueConverters.FloatNode(0f, path);
            }

            return PefValueConverters.FloatNode(tangent, path);
        }

        private static bool IsSameCurve(AnimationCurve curve, AnimationCurve reference)
        {
            if (curve.preWrapMode != reference.preWrapMode || curve.postWrapMode != reference.postWrapMode)
            {
                return false;
            }

            var keys = curve.keys;
            var expected = reference.keys;
            if (keys.Length != expected.Length)
            {
                return false;
            }

            for (var i = 0; i < keys.Length; i++)
            {
                var a = keys[i];
                var b = expected[i];
                if (a.time != b.time || a.value != b.value || a.inTangent != b.inTangent || a.outTangent != b.outTangent
                    || a.inWeight != b.inWeight || a.outWeight != b.outWeight || a.weightedMode != b.weightedMode)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
