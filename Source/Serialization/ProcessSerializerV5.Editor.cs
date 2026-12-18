// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System;
using System.Collections.Generic;
using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.Serialization
{
    /// <summary>
    /// The editor's entry points of <see cref="ProcessSerializerV5"/> (plan 7.4). The runtime reads strictly and through
    /// <see cref="IProcessSerializer"/>; the editor reads leniently, keeps the form record for the save, and writes the root and its parts
    /// as texts in memory, so the editor can write the files itself.
    /// </summary>
    public partial class ProcessSerializerV5
    {
        /// <summary>
        /// Reads the root and its parts leniently (spec 14.2). A process is handed over whenever the document could be read; the read result
        /// carries every diagnostic and the lossy files (spec 14.3). The form record is kept for the next save of the same instance.
        /// </summary>
        /// <param name="rootFileName">The plain file name of the root, such as <c>Gym.mech.yaml</c>.</param>
        /// <param name="rootBytes">The bytes of the root.</param>
        /// <param name="loadPart">Returns the bytes of a part by its plain name, or null when it is missing or unreadable.</param>
        /// <param name="resources">The editor's locator of resources and assets (W39).</param>
        internal PefEditorRead ReadForEditor(string rootFileName, byte[] rootBytes, Func<string, byte[]> loadPart, IPefResourceLocator resources)
        {
            PefReadResult read = PefProcessReader.Read(rootFileName, rootBytes, loadPart, PefReadMode.Lenient);
            if (read.Document == null)
            {
                // The root stopped the read (spec 14.2): nothing is loaded.
                return new PefEditorRead(read, null, Array.Empty<PefMessage>());
            }

            PefMappingImport import = PefProcessMapper.ToProcess(read.Document, read.FormRecord, Registry, resources, isGroup);
            var messages = new List<PefMessage>(import.Failures);
            messages.AddRange(import.Placeholders);
            messages.AddRange(import.Messages);
            if (import.Process == null)
            {
                return new PefEditorRead(read, null, messages);
            }

            // The process is complete: its entities and their data get the deserialization callbacks, as on the runtime load (plan W46).
            PefSerializationCallbacks.RunDeserialized(import.Process);
            if (import.Form != null)
            {
                Remember(import.Process, import.Form);
            }

            return new PefEditorRead(read, import.Process, messages);
        }

        /// <summary>
        /// Produces the texts of a process: the root and every part it lists, in memory (spec 13). Nothing is written. The form record the
        /// process was read with (or saved with last) is used, so an unchanged process gives the same texts (spec 13.6). The record of this
        /// output replaces the old one only after the texts are made.
        /// </summary>
        /// <param name="process">The process to write.</param>
        /// <param name="rootFileName">The plain file name of the root, such as <c>Gym.mech.yaml</c>.</param>
        /// <param name="resources">The editor's locator of resources and assets (W39).</param>
        /// <exception cref="MissingTypeKeyException">A type of the process has no key (plan "Refused save").</exception>
        /// <exception cref="PefWriteException">The model cannot be written (spec 15, NotFinite, PartUnwritable and so on).</exception>
        internal PefEditorWrite WriteForEditor(IProcess process, string rootFileName, IPefResourceLocator resources)
        {
            if (process == null)
            {
                throw new ArgumentNullException(nameof(process));
            }

            if (string.IsNullOrEmpty(rootFileName))
            {
                throw new ArgumentException("The root file name is empty.", nameof(rootFileName));
            }

            Forms.TryGetValue(process, out PefFormRecord form);
            PefSerializationCallbacks.RunSerializing(process);
            PefMappingExport export = PefProcessMapper.ToDocument(process, Registry, resources, form);
            PefWriteResult written = PefProcessWriter.Write(export.Document, export.Form, rootFileName);
            if (export.Form != null)
            {
                Remember(process, export.Form);
            }

            return new PefEditorWrite(written, export.Document, export.Form, export.Messages);
        }

        /// <summary>
        /// The form record the process was read with, or last saved with; null for a process without one.
        /// </summary>
        internal PefFormRecord FormRecordOf(IProcess process)
        {
            Forms.TryGetValue(process, out PefFormRecord form);
            return form;
        }

        /// <summary>Restores editor bookkeeping after an unsuccessful file transaction.</summary>
        internal void RestoreFormRecord(IProcess process, PefFormRecord form)
        {
            Forms.Remove(process);
            if (form != null) Forms.Add(process, form.Clone());
        }

    }

    /// <summary>
    /// The result of <see cref="ProcessSerializerV5.ReadForEditor"/>.
    /// </summary>
    internal sealed class PefEditorRead
    {
        internal PefEditorRead(PefReadResult read, IProcess process, IReadOnlyList<PefMessage> messages)
        {
            Read = read;
            Process = process;
            Messages = messages;
        }

        /// <summary>
        /// The lenient read: diagnostics, lossy files, the document and the form record.
        /// </summary>
        public PefReadResult Read { get; }

        /// <summary>
        /// The process, or null when the root stopped the read or no process could be built.
        /// </summary>
        public IProcess Process { get; }

        /// <summary>
        /// VR Builder's messages of the mapping: failures (no process) and placeholders (kept unknown types).
        /// </summary>
        public IReadOnlyList<PefMessage> Messages { get; }
    }

    /// <summary>
    /// The texts of a process from <see cref="ProcessSerializerV5.WriteForEditor"/>. Nothing has been written when this exists.
    /// </summary>
    internal sealed class PefEditorWrite
    {
        internal PefEditorWrite(PefWriteResult written, PefDocument document, PefFormRecord form, IReadOnlyList<PefMessage> messages)
        {
            Written = written;
            Document = document;
            Form = form;
            Messages = messages;
        }

        /// <summary>
        /// The texts of the root and of the parts that are written, by plain file name, and the parts as the record now lists them.
        /// </summary>
        public PefWriteResult Written { get; }

        /// <summary>
        /// The document the texts were made from; the layout file is written from it.
        /// </summary>
        public PefDocument Document { get; }

        /// <summary>
        /// The form record of the texts; the layout file is written with it.
        /// </summary>
        public PefFormRecord Form { get; }

        /// <summary>
        /// VR Builder's messages of the export (placeholders that are written as they are, and so on).
        /// </summary>
        public IReadOnlyList<PefMessage> Messages { get; }
    }
}
