# Changelog - VR Builder Core Runtime

**v1.2.0 (2026/12/15 - Current)**

*[Added]*
- YAML process format: processes are read from `Name.mech.yaml` and the part files it lists. Processes in the old JSON format (versions 1 to 4) still load.
- `ProcessTypeKeyAttribute` declares the type key of a behaviour, condition, operation, audio data class or lockable property type. `ProcessParameterAttribute` sets the parameter name in the process file.

*[Changed]*
- `ProcessSerializerV5` is the default serializer of `BaseRuntimeConfiguration` and `DefaultEditorConfiguration`. Editor configurations that keep the JSON serializer must override `Serializer` with `NewtonsoftJsonProcessSerializerV4`. The runtime tries the YAML root first whatever is configured.
- Processes that the runtime cannot load as YAML are loaded from JSON, and the reason is logged.
- In YAML process files, a behaviour or condition whose type is not installed (or a value of such a type inside it) is kept as a placeholder. A step holding one does not start. JSON processes read by the JSON reader are not changed and still fail on unknown types.
- Saving a process that holds a type without a type key is refused, and the exception lists every such type.

**v1.1.0 (2026/09/18)**

*[Added]*
- Process entities now have unique identifiers and entity references that can be remapped when copying a process graph.
- Added a shared serializer-backed cloning service for independent copies of entities and their owned graphs.

*[Changed]*
- Reduced repeated graph traversal and allocations during process execution through cached runtime graph data and streamlined lifecycle processing.
- Custom integrations must migrate from entity Clone methods to IEntityCloner and adopt the updated entity reference contracts. IEntity now exposes Id and RegenerateId.

*[Fixed]*
- Fixed handling of processes with no chapters.
- Fixed handling of null data property values and non-generic list entry types.
- Scene reference hash codes are now independent of reference order.
- Serializing a process or chapter now restores the selected step in the source graph, including nested chapters.
