using System;
using System.Collections.Generic;
using System.Text;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The type keys of placeholders that a JSON file gives (plan task 5.2, B5, spec section 11.1, W43). The key is <c>[Unmapped]</c> followed by the old
    /// full type name, reduced to the grammar of section 11.1: the assembly is dropped, nesting becomes dots, and the generic arguments of the type,
    /// without their assemblies, become underscore-joined words after the type's own name (inside the arguments, dots become underscores). A key keeps
    /// at least two segments, so a type without a namespace gets <c>global.</c> in front.
    /// </summary>
    internal static class PefUnmappedTypeKey
    {
        /// <summary>
        /// The tag of every placeholder key that comes from a JSON file.
        /// </summary>
        public const string Tag = "Unmapped";

        /// <summary>
        /// The reserved parameter that keeps the old full type name, assembly included, so that the placeholder converts back when the type is
        /// installed (plan B5, W43). A dollar sign cannot start a C# member, so no real member collides with it.
        /// </summary>
        public const string OriginalTypeParameter = "$originalType";

        /// <summary>
        /// The key of a placeholder for a type name the file gave.
        /// </summary>
        /// <param name="typeName">The full type name as the JSON file has it, for example <c>A.Box`1[[System.Int32, mscorlib]], A</c>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="typeName"/> is null.</exception>
        public static string ForTypeName(string typeName)
        {
            if (typeName == null)
            {
                throw new ArgumentNullException(nameof(typeName));
            }

            string name = WithoutAssembly(typeName);
            int bracket = name.IndexOf('[');
            string outer = bracket < 0 ? name : name.Substring(0, bracket);
            bool hasNamespace = outer.IndexOf('.') >= 0;

            string combined = Outer(outer);
            if (bracket >= 0)
            {
                string arguments = Arguments(name.Substring(bracket));
                if (arguments.Length > 0)
                {
                    combined = combined + "_" + arguments;
                }
            }

            var segments = new List<string>();
            foreach (string raw in combined.Split('.'))
            {
                string segment = Collapse(raw).Trim('_');
                if (segment.Length == 0)
                {
                    continue;
                }

                segments.Add(char.IsDigit(segment[0]) ? "T" + segment : segment);
            }

            if (segments.Count == 0)
            {
                segments.Add("Unknown");
            }

            if (!hasNamespace || segments.Count < 2)
            {
                segments.Insert(0, "global");
            }

            return "[" + Tag + "]" + string.Join(".", segments);
        }

        /// <summary>
        /// The key of a placeholder for a file that gives no type at all: <c>Missing.Behavior</c> or <c>Missing.Condition</c>.
        /// </summary>
        /// <param name="kind">The kind of the entity, <c>Behavior</c> or <c>Condition</c>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="kind"/> is null.</exception>
        public static string ForMissingType(string kind)
        {
            if (kind == null)
            {
                throw new ArgumentNullException(nameof(kind));
            }

            return "[" + Tag + "]Missing." + kind;
        }

        /// <summary>
        /// Tells whether a type key is the key of a placeholder that a file gave with a type name (plan 11.2, B5): it starts with <c>[Unmapped]</c>.
        /// </summary>
        /// <param name="key">The type key. May be null.</param>
        public static bool IsUnmappedKey(string key)
        {
            return key != null && key.StartsWith("[" + Tag + "]", StringComparison.Ordinal);
        }

        /// <summary>
        /// The type name without its assembly: the text before the first comma outside brackets. A name without an assembly is returned trimmed.
        /// </summary>
        /// <param name="typeName">A type name, as a file gives it, with or without its assembly.</param>
        internal static string WithoutAssembly(string typeName)
        {
            int depth = 0;
            for (int i = 0; i < typeName.Length; i++)
            {
                char c = typeName[i];
                if (c == '[')
                {
                    depth++;
                }
                else if (c == ']')
                {
                    depth--;
                }
                else if (c == ',' && depth == 0)
                {
                    return typeName.Substring(0, i).Trim();
                }
            }

            return typeName.Trim();
        }

        /// <summary>
        /// The outer part of the name (before the generic arguments): nesting becomes dots, the arity mark becomes an underscore.
        /// </summary>
        private static string Outer(string outer)
        {
            var mapped = new StringBuilder(outer.Length);
            foreach (char c in outer)
            {
                if (c == '+')
                {
                    mapped.Append('.');
                }
                else if (c == '`')
                {
                    mapped.Append('_');
                }
                else
                {
                    mapped.Append(IsKept(c) || c == '.' ? c : '_');
                }
            }

            return mapped.ToString();
        }

        /// <summary>
        /// The generic arguments as words: every assembly qualifier inside the brackets is dropped, and every other character that is not a letter
        /// or a digit (dots included) becomes an underscore. A comma that starts an argument's assembly is at depth two or more; a comma between two
        /// arguments is at depth one.
        /// </summary>
        private static string Arguments(string bracketed)
        {
            var words = new StringBuilder(bracketed.Length);
            int depth = 0;
            bool skipping = false;
            int skipDepth = 0;
            foreach (char c in bracketed)
            {
                if (skipping)
                {
                    if (c == '[')
                    {
                        depth++;
                    }
                    else if (c == ']')
                    {
                        depth--;
                        if (depth < skipDepth)
                        {
                            skipping = false;
                        }
                    }

                    continue;
                }

                if (c == '[')
                {
                    depth++;
                    words.Append('_');
                }
                else if (c == ']')
                {
                    depth--;
                    words.Append('_');
                }
                else if (c == ',' && depth >= 2)
                {
                    skipping = true;
                    skipDepth = depth;
                }
                else
                {
                    words.Append(IsKept(c) ? c : '_');
                }
            }

            return Collapse(words.ToString()).Trim('_');
        }

        private static bool IsKept(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
        }

        private static string Collapse(string text)
        {
            var result = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c == '_' && result.Length > 0 && result[result.Length - 1] == '_')
                {
                    continue;
                }

                result.Append(c);
            }

            return result.ToString();
        }
    }
}
