using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Reads one mechanics file from its bytes into a <see cref="PefRawFile"/> (spec sections 3, 5, 7, 8.2, 9.2, 9.3 and 15). It does
    /// no I/O and joins nothing: the files of a process are joined by a later step (includes, links, uniqueness across files).
    ///
    /// Checks made here: the YAML subset (<c>Syntax</c>), the header (<c>WrongFormat</c>, <c>UnsupportedVersion</c>), the keys of each
    /// entity (<c>Missing</c>, <c>WrongType</c>, <c>UnknownKey</c>, <c>BadSlug</c>, <c>BadGuid</c>, <c>SlugAndId</c>), the include
    /// strings of child lists (<c>Dangling</c> when the form is wrong), the <c>parts</c> list (<c>RootKeyInPart</c>), and the
    /// file's own <c>ids</c> table with its slugs (<c>SlugNotInTable</c>, <c>UnusedTableEntry</c>, <c>BadSlug</c> and <c>BadGuid</c>
    /// for a table entry). Links and parameters are kept raw; parameters are never checked.
    ///
    /// The mode is not an input: the file always carries the recoveries of section 15, and a caller that wants a strict read refuses
    /// the file when <see cref="PefRawFile.HasErrors"/> is true.
    /// </summary>
    internal static class PefFileReader
    {
        /// <summary>
        /// The <c>format</c> marker of a mechanics file (spec section 3.1).
        /// </summary>
        internal const string MechanicsFormat = "pef-mechanics";

        /// <summary>
        /// The <c>version</c> of the format this reader understands (spec section 3.2).
        /// </summary>
        internal const int SupportedVersion = 2;

        /// <summary>
        /// Reads one mechanics file.
        /// </summary>
        /// <param name="fileName">The plain file name, as it appears in the root's folder and in <c>parts</c>. Not empty.</param>
        /// <param name="bytes">The file's bytes.</param>
        /// <param name="role">Whether the file is the root or a part.</param>
        /// <exception cref="ArgumentNullException">The file name or the bytes are null.</exception>
        /// <exception cref="ArgumentException">The file name is empty, or the role is not a role.</exception>
        public static PefRawFile Read(string fileName, byte[] bytes, PefFileRole role)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            if (fileName.Length == 0)
            {
                throw new ArgumentException("The file name is empty.", nameof(fileName));
            }

            if (bytes == null)
            {
                throw new ArgumentNullException(nameof(bytes));
            }

            if (!Enum.IsDefined(typeof(PefFileRole), role))
            {
                throw new ArgumentException("The role is not a file role.", nameof(role));
            }

            var reading = new FileReading(fileName, role);
            PefNode root;
            try
            {
                root = PefYamlReader.Read(bytes);
            }
            catch (PefSyntaxException exception)
            {
                foreach (var error in exception.Errors)
                {
                    reading.Report(PefDiagnosticKind.Syntax, null, error.Message, error.Line, error.Column);
                }

                return reading.Fatal();
            }

            return reading.Run(root);
        }

        private static bool IsKnownKey(PefEntityKind kind, string key)
        {
            if (key == "slug" || key == "id")
            {
                return true;
            }

            switch (kind)
            {
                case PefEntityKind.Process:
                    return key == "name" || key == "startChapter" || key == "localizationTable" || key == "chapters";
                case PefEntityKind.Chapter:
                    return key == "name" || key == "startStep" || key == "steps";
                case PefEntityKind.Step:
                    return key == "name" || key == "kind" || key == "description" || key == "unlock" || key == "behaviors"
                        || key == "transitions";
                case PefEntityKind.Transition:
                    return key == "to" || key == "conditions";
                case PefEntityKind.Behavior:
                    return key == "type" || key == "name" || key == "params" || key == "behaviors" || key == "chapters";
                case PefEntityKind.Condition:
                    return key == "type" || key == "name" || key == "params";
                default:
                    return false;
            }
        }

        private static string KindName(PefEntityKind kind)
        {
            switch (kind)
            {
                case PefEntityKind.Process:
                    return "process";
                case PefEntityKind.Chapter:
                    return "chapter";
                case PefEntityKind.Step:
                    return "step";
                case PefEntityKind.Transition:
                    return "transition";
                case PefEntityKind.Behavior:
                    return "behavior";
                default:
                    return "condition";
            }
        }

        private static bool HasName(PefEntityKind kind)
        {
            return kind != PefEntityKind.Transition;
        }

        private static bool NameIsRequired(PefEntityKind kind)
        {
            return kind == PefEntityKind.Process || kind == PefEntityKind.Chapter || kind == PefEntityKind.Step;
        }

        /// <summary>
        /// Appends one of the format's own keys to a path. Those keys are plain identifiers, so the identifier check of
        /// <see cref="PefPath.Key"/> is not repeated for every entity. Arbitrary keys of a file still go through <see cref="PefPath.Key"/>.
        /// </summary>
        private static string Field(string parent, string key)
        {
            return string.IsNullOrEmpty(parent) ? key : parent + "." + key;
        }

        private static string Describe(PefNode node)
        {
            if (node == null)
            {
                return "missing";
            }

            switch (node.Kind)
            {
                case PefNodeKind.Text:
                    return "'" + node.AsText + "'";
                case PefNodeKind.Integer:
                    return node.AsInteger.ToString(CultureInfo.InvariantCulture);
                case PefNodeKind.Float:
                    return node.AsFloat.ToString("R", CultureInfo.InvariantCulture);
                case PefNodeKind.Boolean:
                    return node.AsBool ? "true" : "false";
                case PefNodeKind.Mapping:
                    return "a mapping";
                default:
                    return "a list";
            }
        }

        /// <summary>
        /// The state of reading one file. One instance reads one file and is not reused.
        /// </summary>
        private sealed class FileReading
        {
            private readonly string fileName;
            private readonly PefFileRole role;
            private readonly PefFileLocation location;
            private readonly List<Finding> findings = new List<Finding>();
            private readonly List<string> parts = new List<string>();
            private readonly List<TableRecord> table = new List<TableRecord>();
            private readonly Dictionary<string, TableRecord> tableBySlug = new Dictionary<string, TableRecord>(StringComparer.Ordinal);
            private readonly List<PefRawEntity> chapters = new List<PefRawEntity>();
            private readonly List<PefRawEntity> steps = new List<PefRawEntity>();
            private readonly List<PefRawEntity> transitions = new List<PefRawEntity>();
            private readonly List<PefRawEntity> behaviors = new List<PefRawEntity>();
            private readonly List<PefRawEntity> conditions = new List<PefRawEntity>();
            private PefRawEntity process;
            private string processInclude;
            private bool lossy;
            private int readingOrder;

            public FileReading(string fileName, PefFileRole role)
            {
                this.fileName = fileName;
                this.role = role;
                location = role == PefFileRole.Root ? PefFileLocation.Root : PefFileLocation.Part(fileName);
            }

            /// <summary>
            /// Records a diagnostic that does not drop anything from the model.
            /// </summary>
            public void Report(PefDiagnosticKind kind, string path, string message, int line, int column)
            {
                var diagnostic = new PefDiagnostic(
                    kind,
                    fileName,
                    path,
                    message,
                    line > 0 ? line : (int?)null,
                    column > 0 ? column : (int?)null);
                findings.Add(new Finding(diagnostic, line, column, findings.Count));
            }

            /// <summary>
            /// Records a diagnostic whose recovery drops or ignores something from the file: the file is then lossy.
            /// </summary>
            private void Recover(PefDiagnosticKind kind, string path, string message, int line, int column)
            {
                Report(kind, path, message, line, column);
                lossy = true;
            }

            /// <summary>
            /// The result of a file that failed before its content could be read.
            /// </summary>
            public PefRawFile Fatal()
            {
                return new PefRawFile(
                    fileName, role, true, false, SortedDiagnostics(), null, null, null,
                    null, null, null, null, null, null, null);
            }

            /// <summary>
            /// Reads the root mapping of a file whose text was read.
            /// </summary>
            public PefRawFile Run(PefNode root)
            {
                if (root == null || root.Kind != PefNodeKind.Mapping)
                {
                    Report(
                        PefDiagnosticKind.WrongFormat,
                        null,
                        fileName + ": the file is not a mapping, so its format is missing; expected '" + MechanicsFormat + "'.",
                        root == null ? 1 : root.Line,
                        root == null ? 1 : root.Column);
                    return Fatal();
                }

                if (!CheckHeader(root))
                {
                    return Fatal();
                }

                for (var i = 0; i < root.Count; i++)
                {
                    var key = root.Keys[i];
                    var value = root.ValueAt(i);
                    switch (key)
                    {
                        case "format":
                        case "version":
                            break;
                        case "parts":
                            ReadParts(value);
                            break;
                        case "process":
                            ReadProcessBlock(value);
                            break;
                        case "chapters":
                            ReadDefinitions(value, key, PefEntityKind.Chapter, chapters);
                            break;
                        case "steps":
                            ReadDefinitions(value, key, PefEntityKind.Step, steps);
                            break;
                        case "transitions":
                            ReadDefinitions(value, key, PefEntityKind.Transition, transitions);
                            break;
                        case "behaviors":
                            ReadDefinitions(value, key, PefEntityKind.Behavior, behaviors);
                            break;
                        case "conditions":
                            ReadDefinitions(value, key, PefEntityKind.Condition, conditions);
                            break;
                        case "ids":
                            ReadTable(value);
                            break;
                        default:
                            Recover(
                                PefDiagnosticKind.UnknownKey,
                                PefPath.Key(null, key),
                                "The key '" + key + "' is not a key of a mechanics file; it is ignored.",
                                value.Line,
                                value.Column);
                            break;
                    }
                }

                return Finish();
            }

            private bool CheckHeader(PefNode root)
            {
                var valid = true;

                root.TryGet("format", out var format);
                if (format == null || format.Kind != PefNodeKind.Text || format.AsText != MechanicsFormat)
                {
                    valid = false;
                    var at = format ?? root;
                    Report(
                        PefDiagnosticKind.WrongFormat,
                        "format",
                        fileName + ": format is " + Describe(format) + ", expected '" + MechanicsFormat + "'.",
                        at.Line,
                        at.Column);
                }

                root.TryGet("version", out var version);
                if (version == null || version.Kind != PefNodeKind.Integer || version.AsInteger != SupportedVersion)
                {
                    valid = false;
                    var at = version ?? root;
                    Report(
                        PefDiagnosticKind.UnsupportedVersion,
                        "version",
                        fileName + ": version is " + Describe(version) + ", expected " + SupportedVersion.ToString(CultureInfo.InvariantCulture) + ".",
                        at.Line,
                        at.Column);
                }

                return valid;
            }

            private void ReadParts(PefNode value)
            {
                if (role == PefFileRole.Part)
                {
                    Recover(
                        PefDiagnosticKind.RootKeyInPart,
                        "parts",
                        "A part may not list parts; the key is ignored.",
                        value.Line,
                        value.Column);
                    return;
                }

                if (value.Kind != PefNodeKind.Sequence)
                {
                    Recover(
                        PefDiagnosticKind.WrongType,
                        "parts",
                        "'parts' must be a list, found " + Describe(value) + "; it is treated as absent.",
                        value.Line,
                        value.Column);
                    return;
                }

                for (var i = 0; i < value.Count; i++)
                {
                    var item = value.Items[i];
                    if (item.Kind == PefNodeKind.Text)
                    {
                        parts.Add(item.AsText);
                    }
                    else
                    {
                        Recover(
                            PefDiagnosticKind.WrongType,
                            PefPath.Index("parts", i),
                            "A part name must be text, found " + Describe(item) + "; the item is dropped.",
                            item.Line,
                            item.Column);
                    }
                }
            }

            private void ReadProcessBlock(PefNode value)
            {
                const string path = "process";
                if (value.Kind == PefNodeKind.Mapping)
                {
                    process = ReadEntity(value, PefEntityKind.Process, path, role == PefFileRole.Part);
                    return;
                }

                if (value.Kind == PefNodeKind.Text && role == PefFileRole.Root)
                {
                    if (PefKeyGrammar.TryParseInclude(value.AsText, out var key))
                    {
                        processInclude = key;
                    }
                    else
                    {
                        Recover(
                            PefDiagnosticKind.Dangling,
                            path,
                            "The process include '" + value.AsText + "' is not '@' followed by a key; it is dropped.",
                            value.Line,
                            value.Column);
                    }

                    return;
                }

                var message = value.Kind == PefNodeKind.Text
                    ? "A part may not include its process; the key is treated as absent."
                    : "'process' must be a mapping, found " + Describe(value) + "; it is treated as absent.";
                Recover(PefDiagnosticKind.WrongType, path, message, value.Line, value.Column);
            }

            private void ReadDefinitions(PefNode value, string key, PefEntityKind kind, List<PefRawEntity> target)
            {
                if (value.Kind != PefNodeKind.Sequence)
                {
                    Recover(
                        PefDiagnosticKind.WrongType,
                        key,
                        "'" + key + "' must be a list, found " + Describe(value) + "; it is treated as empty.",
                        value.Line,
                        value.Column);
                    return;
                }

                for (var i = 0; i < value.Count; i++)
                {
                    var item = value.Items[i];
                    var path = PefPath.Index(key, i);
                    if (item.Kind == PefNodeKind.Mapping)
                    {
                        target.Add(ReadEntity(item, kind, path, true));
                    }
                    else
                    {
                        Recover(
                            PefDiagnosticKind.WrongType,
                            path,
                            "A " + KindName(kind) + " definition must be a mapping, found " + Describe(item) + "; the item is dropped.",
                            item.Line,
                            item.Column);
                    }
                }
            }

            private void ReadTable(PefNode value)
            {
                if (value.Kind != PefNodeKind.Mapping)
                {
                    Recover(
                        PefDiagnosticKind.WrongType,
                        "ids",
                        "'ids' must be a mapping, found " + Describe(value) + "; it is treated as absent.",
                        value.Line,
                        value.Column);
                    return;
                }

                for (var i = 0; i < value.Count; i++)
                {
                    var key = value.Keys[i];
                    var entry = value.ValueAt(i);
                    var path = PefPath.Key("ids", key);

                    var keyIsSlug = PefKeyGrammar.IsSlug(key);
                    if (!keyIsSlug)
                    {
                        Recover(
                            PefDiagnosticKind.BadSlug,
                            path,
                            "The table key '" + key + "' is not a slug; the entry is dropped.",
                            entry.Line,
                            entry.Column);
                    }

                    var valueIsGuid = false;
                    var guid = Guid.Empty;
                    if (entry.Kind == PefNodeKind.Text)
                    {
                        valueIsGuid = PefKeyGrammar.TryParseGuid(entry.AsText, out guid);
                        if (!valueIsGuid)
                        {
                            Recover(
                                PefDiagnosticKind.BadGuid,
                                path,
                                "The table value '" + entry.AsText + "' is not a GUID; the entry is dropped.",
                                entry.Line,
                                entry.Column);
                        }
                    }
                    else
                    {
                        Recover(
                            PefDiagnosticKind.WrongType,
                            path,
                            "The table value must be a GUID text, found " + Describe(entry) + "; the entry is dropped.",
                            entry.Line,
                            entry.Column);
                    }

                    if (keyIsSlug && valueIsGuid)
                    {
                        var record = new TableRecord(key, guid, path, entry.Line, entry.Column);
                        table.Add(record);
                        tableBySlug.Add(key, record);
                    }
                }
            }

            /// <summary>
            /// Reads one entity block. The result is returned even when the entity is dropped, so that the errors inside it are still
            /// reported; the dropped flag removes it and everything under it when the file is finished.
            /// </summary>
            private PefRawEntity ReadEntity(PefNode node, PefEntityKind kind, string path, bool isDefinition)
            {
                var entity = new PefRawEntity(kind, location, path, node.Line, node.Column, isDefinition, readingOrder++);

                for (var i = 0; i < node.Count; i++)
                {
                    var key = node.Keys[i];
                    if (!IsKnownKey(kind, key))
                    {
                        var value = node.ValueAt(i);
                        Recover(
                            PefDiagnosticKind.UnknownKey,
                            PefPath.Key(path, key),
                            "The key '" + key + "' is not a key of a " + KindName(kind) + "; it is ignored.",
                            value.Line,
                            value.Column);
                    }
                }

                ReadIdentity(node, kind, path, entity);

                if (HasName(kind))
                {
                    ReadName(node, kind, path, entity);
                }

                switch (kind)
                {
                    case PefEntityKind.Process:
                        entity.StartLink = ReadOptionalText(node, "startChapter", path);
                        entity.LocalizationTable = ReadOptionalText(node, "localizationTable", path);
                        ReadChildren(node, "chapters", path, PefEntityKind.Chapter, entity.Chapters);
                        break;
                    case PefEntityKind.Chapter:
                        entity.StartLink = ReadOptionalText(node, "startStep", path);
                        ReadChildren(node, "steps", path, PefEntityKind.Step, entity.Steps);
                        break;
                    case PefEntityKind.Step:
                        entity.StepKind = ReadOptionalText(node, "kind", path);
                        entity.Description = ReadOptionalText(node, "description", path);
                        ReadUnlock(node, path, entity);
                        ReadChildren(node, "behaviors", path, PefEntityKind.Behavior, entity.Behaviors);
                        ReadChildren(node, "transitions", path, PefEntityKind.Transition, entity.Transitions);
                        break;
                    case PefEntityKind.Transition:
                        entity.To = ReadOptionalText(node, "to", path);
                        ReadChildren(node, "conditions", path, PefEntityKind.Condition, entity.Conditions);
                        break;
                    case PefEntityKind.Behavior:
                        entity.Type = ReadType(node, kind, path, entity);
                        entity.Params = ReadParams(node, path);
                        ReadChildren(node, "behaviors", path, PefEntityKind.Behavior, entity.Behaviors);
                        ReadChildren(node, "chapters", path, PefEntityKind.Chapter, entity.Chapters);
                        break;
                    case PefEntityKind.Condition:
                        entity.Type = ReadType(node, kind, path, entity);
                        entity.Params = ReadParams(node, path);
                        break;
                }

                return entity;
            }

            /// <summary>
            /// The identity of an entity: exactly one of <c>slug</c> or <c>id</c> (spec section 5.1). A slug is kept as text and gets its
            /// GUID from the file's table later; an id is read here.
            /// </summary>
            private void ReadIdentity(PefNode node, PefEntityKind kind, string path, PefRawEntity entity)
            {
                var hasSlug = node.TryGet("slug", out var slugNode);
                var hasId = node.TryGet("id", out var idNode);

                if (!hasSlug && !hasId)
                {
                    Recover(
                        PefDiagnosticKind.Missing,
                        path,
                        "The " + KindName(kind) + " has neither a 'slug' nor an 'id'; it is dropped.",
                        node.Line,
                        node.Column);
                    entity.Dropped = true;
                    return;
                }

                // Spec section 15: a WrongType key is treated as absent. Missing is reported only when no key was written.
                var slugIsText = hasSlug && slugNode.Kind == PefNodeKind.Text;
                if (slugIsText && hasId)
                {
                    Recover(
                        PefDiagnosticKind.SlugAndId,
                        Field(path, "id"),
                        "The " + KindName(kind) + " has both a 'slug' and an 'id'; the id is ignored.",
                        idNode.Line,
                        idNode.Column);
                    if (idNode.Kind == PefNodeKind.Text && PefKeyGrammar.TryParseGuid(idNode.AsText, out var writtenId))
                    {
                        entity.WrittenId = writtenId;
                    }
                }

                if (hasSlug)
                {
                    var slugPath = Field(path, "slug");
                    if (!slugIsText)
                    {
                        Recover(
                            PefDiagnosticKind.WrongType,
                            slugPath,
                            "'slug' must be text, found " + Describe(slugNode) + "; it is treated as absent.",
                            slugNode.Line,
                            slugNode.Column);
                    }
                    else if (!PefKeyGrammar.IsSlug(slugNode.AsText))
                    {
                        Recover(
                            PefDiagnosticKind.BadSlug,
                            slugPath,
                            "The slug '" + slugNode.AsText + "' does not match the slug grammar or has the shape of a GUID; the "
                            + KindName(kind) + " is dropped.",
                            slugNode.Line,
                            slugNode.Column);
                        entity.Dropped = true;
                        return;
                    }
                    else
                    {
                        entity.Slug = slugNode.AsText;
                        return;
                    }
                }

                // No usable slug: the id decides, and when there is none the entity is dropped by the WrongType alone.
                if (!hasId)
                {
                    entity.Dropped = true;
                    return;
                }

                var idPath = Field(path, "id");
                if (idNode.Kind != PefNodeKind.Text)
                {
                    Recover(
                        PefDiagnosticKind.WrongType,
                        idPath,
                        "'id' must be text, found " + Describe(idNode) + "; the " + KindName(kind) + " is dropped.",
                        idNode.Line,
                        idNode.Column);
                    entity.Dropped = true;
                }
                else if (!PefKeyGrammar.TryParseGuid(idNode.AsText, out var guid))
                {
                    Recover(
                        PefDiagnosticKind.BadGuid,
                        idPath,
                        "The id '" + idNode.AsText + "' is not a GUID; the " + KindName(kind) + " is dropped.",
                        idNode.Line,
                        idNode.Column);
                    entity.Dropped = true;
                }
                else
                {
                    entity.Guid = guid;
                }
            }

            private void ReadName(PefNode node, PefEntityKind kind, string path, PefRawEntity entity)
            {
                var namePath = Field(path, "name");
                var required = NameIsRequired(kind);

                if (node.TryGet("name", out var nameNode))
                {
                    if (nameNode.Kind == PefNodeKind.Text)
                    {
                        entity.Name = nameNode.AsText;
                        return;
                    }

                    if (required)
                    {
                        Recover(
                            PefDiagnosticKind.WrongType,
                            namePath,
                            "'name' must be text, found " + Describe(nameNode) + "; the " + KindName(kind) + " is dropped.",
                            nameNode.Line,
                            nameNode.Column);
                        entity.Dropped = true;
                    }
                    else
                    {
                        Recover(
                            PefDiagnosticKind.WrongType,
                            namePath,
                            "'name' must be text, found " + Describe(nameNode) + "; it is treated as absent.",
                            nameNode.Line,
                            nameNode.Column);
                    }

                    return;
                }

                if (required)
                {
                    // A missing required name is read as empty and does not make the file lossy (spec section 15).
                    Report(
                        PefDiagnosticKind.Missing,
                        namePath,
                        "The " + KindName(kind) + " has no 'name'; an empty name is used.",
                        node.Line,
                        node.Column);
                }
            }

            private string ReadOptionalText(PefNode node, string key, string path)
            {
                if (!node.TryGet(key, out var value))
                {
                    return null;
                }

                if (value.Kind == PefNodeKind.Text)
                {
                    return value.AsText;
                }

                Recover(
                    PefDiagnosticKind.WrongType,
                    Field(path, key),
                    "'" + key + "' must be text, found " + Describe(value) + "; it is treated as absent.",
                    value.Line,
                    value.Column);
                return null;
            }

            private string ReadType(PefNode node, PefEntityKind kind, string path, PefRawEntity entity)
            {
                var typePath = Field(path, "type");
                if (!node.TryGet("type", out var typeNode))
                {
                    Recover(
                        PefDiagnosticKind.Missing,
                        typePath,
                        "The " + KindName(kind) + " has no 'type'; it is dropped.",
                        node.Line,
                        node.Column);
                    entity.Dropped = true;
                    return null;
                }

                if (typeNode.Kind != PefNodeKind.Text)
                {
                    Recover(
                        PefDiagnosticKind.WrongType,
                        typePath,
                        "'type' must be text, found " + Describe(typeNode) + "; the " + KindName(kind) + " is dropped.",
                        typeNode.Line,
                        typeNode.Column);
                    entity.Dropped = true;
                    return null;
                }

                return typeNode.AsText;
            }

            private PefNode ReadParams(PefNode node, string path)
            {
                var paramsPath = Field(path, "params");
                if (!node.TryGet("params", out var value))
                {
                    return PefNode.Mapping();
                }

                if (value.Kind == PefNodeKind.Mapping)
                {
                    return value;
                }

                Recover(
                    PefDiagnosticKind.WrongType,
                    paramsPath,
                    "'params' must be a mapping, found " + Describe(value) + "; it is treated as absent.",
                    value.Line,
                    value.Column);
                return PefNode.Mapping();
            }

            /// <summary>
            /// Reads a child list (spec section 8.2): each item is an in-place entity or an include string.
            /// </summary>
            private void ReadChildren(PefNode node, string key, string path, PefEntityKind childKind, List<PefRawChild> target)
            {
                if (!node.TryGet(key, out var list))
                {
                    return;
                }

                var listPath = Field(path, key);
                if (list.Kind != PefNodeKind.Sequence)
                {
                    Recover(
                        PefDiagnosticKind.WrongType,
                        listPath,
                        "'" + key + "' must be a list, found " + Describe(list) + "; it is treated as empty.",
                        list.Line,
                        list.Column);
                    return;
                }

                for (var i = 0; i < list.Count; i++)
                {
                    var item = list.Items[i];
                    var itemPath = PefPath.Index(listPath, i);
                    if (item.Kind == PefNodeKind.Mapping)
                    {
                        target.Add(new PefRawChild(ReadEntity(item, childKind, itemPath, false)));
                    }
                    else if (item.Kind == PefNodeKind.Text)
                    {
                        if (PefKeyGrammar.TryParseInclude(item.AsText, out var includeKey))
                        {
                            target.Add(new PefRawChild(includeKey, itemPath, item.Line, item.Column));
                        }
                        else
                        {
                            Recover(
                                PefDiagnosticKind.Dangling,
                                itemPath,
                                "The include '" + item.AsText + "' is not '@' followed by a slug or GUID; the include is removed.",
                                item.Line,
                                item.Column);
                        }
                    }
                    else
                    {
                        Recover(
                            PefDiagnosticKind.WrongType,
                            itemPath,
                            "A " + KindName(childKind) + " must be a mapping or an include, found " + Describe(item) + "; the item is dropped.",
                            item.Line,
                            item.Column);
                    }
                }
            }

            /// <summary>
            /// Reads the unlock list of a step (spec section 10.4). An entry needs both <c>objects</c> and <c>properties</c>, well-typed (W11).
            /// </summary>
            private void ReadUnlock(PefNode node, string path, PefRawEntity entity)
            {
                if (!node.TryGet("unlock", out var list))
                {
                    return;
                }

                var listPath = Field(path, "unlock");
                if (list.Kind != PefNodeKind.Sequence)
                {
                    Recover(
                        PefDiagnosticKind.WrongType,
                        listPath,
                        "'unlock' must be a list, found " + Describe(list) + "; it is treated as empty.",
                        list.Line,
                        list.Column);
                    return;
                }

                for (var i = 0; i < list.Count; i++)
                {
                    var item = list.Items[i];
                    var itemPath = PefPath.Index(listPath, i);
                    if (item.Kind != PefNodeKind.Mapping)
                    {
                        Recover(
                            PefDiagnosticKind.WrongType,
                            itemPath,
                            "An unlock entry must be a mapping, found " + Describe(item) + "; the entry is dropped.",
                            item.Line,
                            item.Column);
                        continue;
                    }

                    for (var k = 0; k < item.Count; k++)
                    {
                        var key = item.Keys[k];
                        if (key != "objects" && key != "properties")
                        {
                            var value = item.ValueAt(k);
                            Recover(
                                PefDiagnosticKind.UnknownKey,
                                PefPath.Key(itemPath, key),
                                "The key '" + key + "' is not a key of an unlock entry; it is ignored.",
                                value.Line,
                                value.Column);
                        }
                    }

                    var entry = new PefRawUnlockEntry(itemPath, item.Line, item.Column);
                    var objectsOk = ReadTextList(item, "objects", itemPath, entry.Objects);
                    var propertiesOk = ReadTextList(item, "properties", itemPath, entry.Properties);
                    if (objectsOk && propertiesOk)
                    {
                        entity.Unlock.Add(entry);
                    }
                }
            }

            private bool ReadTextList(PefNode owner, string key, string ownerPath, List<string> target)
            {
                var keyPath = Field(ownerPath, key);
                if (!owner.TryGet(key, out var list))
                {
                    Recover(
                        PefDiagnosticKind.Missing,
                        keyPath,
                        "The unlock entry has no '" + key + "'; the entry is dropped.",
                        owner.Line,
                        owner.Column);
                    return false;
                }

                if (list.Kind != PefNodeKind.Sequence)
                {
                    Recover(
                        PefDiagnosticKind.WrongType,
                        keyPath,
                        "'" + key + "' must be a list, found " + Describe(list) + "; the entry is dropped.",
                        list.Line,
                        list.Column);
                    return false;
                }

                var valid = true;
                for (var i = 0; i < list.Count; i++)
                {
                    var item = list.Items[i];
                    if (item.Kind == PefNodeKind.Text)
                    {
                        target.Add(item.AsText);
                    }
                    else
                    {
                        Recover(
                            PefDiagnosticKind.WrongType,
                            PefPath.Index(keyPath, i),
                            "An item of '" + key + "' must be text, found " + Describe(item) + "; the entry is dropped.",
                            item.Line,
                            item.Column);
                        valid = false;
                    }
                }

                return valid;
            }

            /// <summary>
            /// Finishes the file: resolves each surviving slug through the file's table, reports the table entries that name nothing,
            /// removes every dropped entity with its subtree, and returns the file.
            /// </summary>
            private PefRawFile Finish()
            {
                if (process != null && !process.Dropped)
                {
                    ResolveSlugs(process);
                }

                foreach (var definition in Definitions())
                {
                    if (!definition.Dropped)
                    {
                        ResolveSlugs(definition);
                    }
                }

                var surviving = new List<PefRawTableEntry>();
                foreach (var record in table)
                {
                    if (record.Matched)
                    {
                        surviving.Add(new PefRawTableEntry(record.Slug, record.Guid, record.Path, record.Line, record.Column));
                    }
                    else
                    {
                        Recover(
                            PefDiagnosticKind.UnusedTableEntry,
                            record.Path,
                            "The ids entry '" + record.Slug + "' names no slug of this file's tree; the entry is dropped.",
                            record.Line,
                            record.Column);
                    }
                }

                if (process != null && process.Dropped)
                {
                    process = null;
                }

                chapters.RemoveAll(entity => entity.Dropped);
                steps.RemoveAll(entity => entity.Dropped);
                transitions.RemoveAll(entity => entity.Dropped);
                behaviors.RemoveAll(entity => entity.Dropped);
                conditions.RemoveAll(entity => entity.Dropped);

                if (process != null)
                {
                    Prune(process);
                }

                foreach (var definition in Definitions())
                {
                    Prune(definition);
                }

                var entities = Collect();

                return new PefRawFile(
                    fileName,
                    role,
                    false,
                    lossy,
                    SortedDiagnostics(),
                    parts,
                    processInclude,
                    process,
                    chapters,
                    steps,
                    transitions,
                    behaviors,
                    conditions,
                    surviving,
                    entities);
            }

            private IEnumerable<PefRawEntity> Definitions()
            {
                return chapters.Concat(steps).Concat(transitions).Concat(behaviors).Concat(conditions).ToList();
            }

            /// <summary>
            /// Gives each surviving entity under <paramref name="entity"/> its GUID through this file's table (spec section 5.3). An entity
            /// whose slug has no entry is dropped with its subtree.
            /// </summary>
            private void ResolveSlugs(PefRawEntity entity)
            {
                if (entity.Slug != null)
                {
                    if (!tableBySlug.TryGetValue(entity.Slug, out var record))
                    {
                        Recover(
                            PefDiagnosticKind.SlugNotInTable,
                            Field(entity.Path, "slug"),
                            "The slug '" + entity.Slug + "' has no entry in the ids table of this file; the " + KindName(entity.Kind) + " is dropped.",
                            entity.Line,
                            entity.Column);
                        entity.Dropped = true;
                        return;
                    }

                    entity.Guid = record.Guid;
                    record.Matched = true;
                }

                foreach (var child in ChildrenOf(entity))
                {
                    if (child.Entity != null && !child.Entity.Dropped)
                    {
                        ResolveSlugs(child.Entity);
                    }
                }
            }

            /// <summary>
            /// Removes the dropped children of every entity under <paramref name="entity"/>. Iterative.
            /// </summary>
            private static void Prune(PefRawEntity entity)
            {
                var pending = new Stack<PefRawEntity>();
                pending.Push(entity);
                while (pending.Count > 0)
                {
                    var current = pending.Pop();
                    foreach (var list in ChildLists(current))
                    {
                        list.RemoveAll(child => child.Entity != null && child.Entity.Dropped);
                        foreach (var child in list)
                        {
                            if (child.Entity != null)
                            {
                                pending.Push(child.Entity);
                            }
                        }
                    }
                }
            }

            private List<PefRawEntity> Collect()
            {
                var collected = new List<PefRawEntity>();
                var pending = new Stack<PefRawEntity>();
                if (process != null)
                {
                    pending.Push(process);
                }

                foreach (var definition in Definitions())
                {
                    pending.Push(definition);
                }

                while (pending.Count > 0)
                {
                    var current = pending.Pop();
                    collected.Add(current);
                    foreach (var child in ChildrenOf(current))
                    {
                        if (child.Entity != null)
                        {
                            pending.Push(child.Entity);
                        }
                    }
                }

                return collected.OrderBy(entity => entity.ReadingOrder).ToList();
            }

            private static IEnumerable<PefRawChild> ChildrenOf(PefRawEntity entity)
            {
                foreach (var list in ChildLists(entity))
                {
                    foreach (var child in list)
                    {
                        yield return child;
                    }
                }
            }

            private static IEnumerable<List<PefRawChild>> ChildLists(PefRawEntity entity)
            {
                yield return entity.Chapters;
                yield return entity.Steps;
                yield return entity.Behaviors;
                yield return entity.Transitions;
                yield return entity.Conditions;
            }

            private List<PefDiagnostic> SortedDiagnostics()
            {
                return findings
                    .OrderBy(finding => finding.Line)
                    .ThenBy(finding => finding.Column)
                    .ThenBy(finding => finding.Sequence)
                    .Select(finding => finding.Diagnostic)
                    .ToList();
            }

            private sealed class Finding
            {
                public Finding(PefDiagnostic diagnostic, int line, int column, int sequence)
                {
                    Diagnostic = diagnostic;
                    Line = line;
                    Column = column;
                    Sequence = sequence;
                }

                public PefDiagnostic Diagnostic { get; }

                public int Line { get; }

                public int Column { get; }

                public int Sequence { get; }
            }

            private sealed class TableRecord
            {
                public TableRecord(string slug, Guid guid, string path, int line, int column)
                {
                    Slug = slug;
                    Guid = guid;
                    Path = path;
                    Line = line;
                    Column = column;
                }

                public string Slug { get; }

                public Guid Guid { get; }

                public string Path { get; }

                public int Line { get; }

                public int Column { get; }

                public bool Matched { get; set; }
            }
        }
    }
}
