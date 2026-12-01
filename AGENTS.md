# AGENTS.md
This file provides guidance to AI agents when working with code in this repository.

## Project Overview
This repository contains MindPort Process Engine (`co.mindport.processengine`), the shared runtime process architecture used by VR Builder (Unity) and, in a future version, by Tinkerflow (Godot).

If existing, use the parent or workspace-root `AGENTS.md` for global rules such as MCP usage, coding style, Git workflow, and reporting format.

## Directory Structure
```text
[Package Root]
├── Source/                       # Runtime source in the VRBuilder.Core assembly
│   ├── Attributes/               # Metadata used by editor drawers and process authoring tools
│   ├── Behaviors/                # Built-in process behaviors and execution-stage contracts
│   ├── Conditions/               # Built-in completion conditions
│   ├── Configuration/            # Runtime services, scene configuration, and modes
│   ├── Entities/Factories/       # Process, chapter, step, and transition construction
│   ├── EntityOwners/             # Sequential, parallel, and folded lifecycle orchestration
│   ├── IO/                       # Platform file systems and process asset strategies
│   ├── ProcessController/        # Process loading and standard/spectator controllers
│   ├── ProcessValidation/        # Runtime validation contracts and report entries
│   ├── Properties/               # Serializable data, scene object, and operation properties
│   ├── SceneObjects/             # GUID-based scene object registration and references
│   ├── Serialization/            # ProcessSerializerV5 (default pef YAML, Pef/), V1-V4 JSON serializers, Unity value converters
│   ├── TextToSpeech/             # Provider contracts, settings, and file/SAPI providers
│   ├── UI/                       # Runtime console, keyboard, selectable values, and spectator UI
│   ├── Unity/                    # Shared Unity helpers and singleton infrastructure
│   └── Utils/                    # Runtime utilities, audio data, Bezier, and particle helpers
├── package.json                  # Unity package identity and compatibility
└── README.md                     # Package summary
```

## Architecture
- `VRBuilder.Core.asmdef` defines the single runtime assembly. It references Input System, Localization, and Newtonsoft JSON behind compile/version defines.
- `IProcess`, `IChapter`, `IStep`, and `ITransition` define the process hierarchy. Concrete entities keep serializable data in nested `EntityData` types.
- `LifeCycle`, `StageProcess`, and `EntityOwners/*` coordinate activation, active execution, deactivation, aborting, and fast-forward behavior.
- `ProcessRunner` owns active process execution and exposes process, chapter, step, transition, and fast-forward events.
- `RuntimeConfigurator` composes runtime services. Controllers in `ProcessController/` load and operate processes in scenes.
- `Serialization/ProcessSerializerV5.cs` is the default process serializer (`Process exchange format` spec, pef YAML). `ProcessToByteArray` returns only the root `Name.mech.yaml` (mechanics). The editor store (`ProcessSerializerV5.Editor.cs`) writes the parts, `Name.layout.yaml` (graph layout) and `Name.user.yaml` (per-user editor positions). Its implementation lives in `Serialization/Pef/`. Older V1-V4 JSON is read through `Pef/PefJsonImport.cs` and written as YAML on the next save.
- `NewtonsoftJsonProcessSerializerV4` remains for JSON-only configurations and for the entity, chapter, step and manifest fragments that V5 delegates to it.
- `IO/` holds the platform file systems, the process asset strategies and `PefNamedFileLoader`, which form the persisted boundary together with `Serialization/`. Scene references use stable GUID-based identities from `SceneObjects/`.
- Behavior and condition types are persisted under their `[ProcessTypeKey]` and their parameters under `[ProcessParameter]` names (or the C# member name). See "Behaviors and Conditions in the V5 Format".

## Package Boundaries
- Treat public interfaces, nested `EntityData` types, serialization attributes, parameter names, and namespaces as compatibility contracts. For V5 files the contracts are the type key and the parameter name, not the C# class name. Changes can break extensions, saved `.mech.yaml` files, or the conversion of older JSON.
- Keep runtime logic in this package. Editor-only behavior belongs in `co.mindport.vrbuilder.core`; existing `UNITY_EDITOR` sections support runtime types inside editor sessions and must remain guarded.
- Preserve platform-specific paths and compile guards for Android, WebGL, Input System, Unity versions, and editor-only APIs.
- Keep entity lifecycle transitions deterministic. New behaviors and conditions must implement existing data and lifecycle contracts instead of bypassing `LifeCycle` or `ProcessRunner`.
- Keep scene object references GUID-based. Do not replace them with transient instance IDs or direct scene lookups in serialized data.
- Coordinate dependency changes with consuming VR Builder Core package setup. Update `VRBuilder.Core.asmdef` references, defines, and version defines together.
- Preserve Unity `.meta` files and GUIDs. Do not move or rename serialized types without an explicit migration plan.

## Authoritative Files
- `package.json`: package identity, version, repository, and minimum Unity version.
- `Source/VRBuilder.Core.asmdef`: assembly references, compile constraints, and version defines.
- `Source/IProcess.cs`, `Source/IChapter.cs`, `Source/IStep.cs`, `Source/ITransition.cs`: process model contracts.
- `Source/LifeCycle.cs`, `Source/ProcessRunner.cs`: execution state and runtime event flow.
- `Source/Configuration/RuntimeConfigurator.cs`: runtime service composition.
- `Source/Serialization/ProcessSerializerV5.cs` and `Source/Serialization/Pef/*`: persisted process format. Key contracts: `ProcessTypeKeyAttribute.cs`, `ProcessParameterAttribute.cs`, `ProcessTypeRegistry.cs`, `PefTypeKeyGrammar.cs`, `PefParameterCatalogue.cs` (parameters), `PefProcessMapper.cs` (entity mapping).
- `Source/Serialization/*` (V4 JSON) and `Source/IO/*`: legacy JSON and platform storage contracts.

## Behaviors and Conditions in the V5 Format
The developer guide with full examples is `VR-Builder/Documentation~/index.md`, section "Developer guide". Format rules are in the spec `VR-Builder-Core-Runtime/plan/Process exchange format.md`, sections 11.1 to 11.3.

Rules for agents:
- Every concrete behavior or condition carries `[ProcessTypeKey("[Tag]Area.Name")]` on the entity class (not on `EntityData`). A save that holds a type without a usable key is refused, and the error names every such type.
- Open generics carry one attribute per closed type, each with `closedType` (for example `typeof(SetValueBehavior<float>)`). A non-generic type carries exactly one key.
- Key form: `[Tag]Segment.Segment...`. Tag starts with an ASCII letter, then letters or digits. Segments start with a letter and may contain letters, digits and `_`. `[VRB]` is VR Builder's tag. Use your own tag and never derive it from an assembly or namespace.
- A key is frozen. Renaming the C# class, its namespace or its `EntityData` changes no file. Changing a key changes saved files: the format has no alias, so old files load as placeholders.
- Parameters are public `[DataMember]` properties with a setter (or public fields) of `EntityData` or of nested value classes. A property without a setter saves but cannot load: the entity becomes a placeholder. The exception is an `EntityReference<T>` member, which is updated in place. The default parameter name is the C# member name. Only a `[ProcessParameter]` name is checked (it must be PascalCase, or the save is refused). A C# member name is not checked, but it should be PascalCase (spec 11.3). Two members with one parameter name refuse the save. Use `[ProcessParameter("Name")]` to freeze a name. When a member is renamed without it, the old value stays in the file as an unknown key, written back unread, and the member loads its default.
- `Name`, `Metadata`, `IsCompleted`, `IsOptionalChapter`, `[IgnoreDataMember]`, `[Obsolete]`, static members and entity lists are never parameters.
- Use only the value types the format supports (table in `index.md`). A `Nullable<T>` holding a value, custom structs, `Quaternion`, `Vector2Int`/`Vector3Int`, and dictionaries with non-string keys are refused on save. Null is omitted. Structs are refused because the object converter takes only classes and interfaces. Colors, animation curves and resource assets are lossy.
- A value whose declared type is abstract or an interface, or whose runtime type differs from its declared type, needs a type key on its runtime class. A concrete value class with the declared type needs no key.
- Entity constructors: keep a public parameterless constructor marked `[JsonConstructor, Preserve]`, as the built-ins do. Reading creates entities through it.
- Legacy V4 JSON stores full C# type names, so a class rename also affects JSON loading. Such a file becomes a placeholder unless exactly one installed type has the full name.
- Keyed types are found by reflection over the loaded assemblies. The default registry is built once per session and is tolerant: a type with a key problem is left out, and saving an instance of it is refused.

Checklist for a new behavior or condition:
1. Entity class with `[DataContract(IsReference = true)]` (every built-in entity has it, and V4 JSON relies on it; the V5 format itself reads only `[DataMember]`), `EntityData` nested with `[DataContract(IsReference = true)]` recommended, and a parameterless constructor marked `[JsonConstructor, Preserve]`.
2. Exactly one `[ProcessTypeKey]` per concrete type (or one per closed type of an open generic), with a tag other than `VRB`.
3. Parameters: `[DataMember]`, PascalCase names, supported value types only, `[ProcessParameter]` for any renamed member.
4. Lifecycle: behaviors override `GetActivatingProcess`, `GetActiveProcess` and `GetDeactivatingProcess`; conditions override `GetActiveProcess`. No bypass of `LifeCycle`.
5. Editor integration as needed: a `MenuItem<IBehavior>` or `MenuItem<ICondition>` subclass with a public parameterless constructor (the allowed-items settings create it), and an optional `[DefaultProcessDrawer]` (IMGUI) and `[DefaultProcessElementDrawer]` (UI Toolkit) drawer.
6. Tests: the key resolves through `ProcessTypeRegistry`, and a process that holds the entity round-trips through the serializer (see the worked example in `index.md`).

## Sibling Repositories
### When environment is Unity
- VR Builder Core consumes and extends this package: `co.mindport.vrbuilder.core`.
- VR Builder Pro extends VR Builder Core and this runtime: `co.mindport.vrbuilder.pro`.
- Tests live in `co.mindport.vrbuilder.tests`. Implement tests there unless instructed otherwise.
- If required sibling repository is unavailable, report once and continue with available scope.

## Validation Checklist
### When environment is Unity
- Confirm change belongs in shared process runtime rather than Core editor or Pro layer.
- Run Unity compilation with `NEWTONSOFT_JSON` and `UNITY_LOCALIZATION` available.
- Run relevant EditMode or PlayMode tests from `co.mindport.vrbuilder.tests`; prioritize lifecycle, process hierarchy, serialization, IO, properties, and scene object tests matching changed area.
- Enter Play mode when execution, controller, configuration, scene reference, or platform behavior changes.
- Verify serialized process compatibility when changing data contracts, converters, factories, attributes, type keys, or parameter names. Run the `Pef` tests in `Core/Core/EditMode/Serialization/Pef` of the tests package (for example `PefTypeKeyTests`, `PefTypeRegistryTests`, `PefPackageTypeKeyTests`).
- Report checks actually run and remaining platform-specific uncertainty.
