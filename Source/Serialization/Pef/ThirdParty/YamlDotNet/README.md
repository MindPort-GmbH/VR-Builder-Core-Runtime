# Vendored YamlDotNet (scanner and parser only)

- Version: YamlDotNet 18.1.0
- Source: https://github.com/aaubry/YamlDotNet, tag commit `748334a8fa7c227740018b284b71ad95cc6b7fc7`
- Archive: `YamlDotNet-18.1.0.tar.gz`, SHA-256 `80a782fc79475b7c09bf92a27e7084b5eb2cdabd90bf6a02ae7311f96e0ceef8`
- Licences: `LICENSE.txt` (MIT, YamlDotNet) and `LICENSE-libyaml` (libyaml, MIT), copied from the archive.
- Licence headers: every file keeps the archive's header text. The only change to a header is the namespace, which does not appear in the header.

## What is included

`Core/` (scanner, parser, events, tokens, look-ahead buffer, object pool) and the helpers that remain in `Helpers/`.
No emitter, serializer, object model, merging parser, or helpers that only those use. Files removed for VR Builder:
`ForwardAnchorNotSupportedException.cs`, `AnchorNotFoundException.cs`, `RecursionLevel.cs`,
`MaximumRecursionLevelReachedException.cs`, `ObjectPool/StringLookAheadBufferPool.cs`, `ParserExtensions.cs`,
`CultureInfoAdapter.cs`, `Helpers/DictionaryExtensions.cs`, `Helpers/IOrderedDictionary.cs`,
`Helpers/ReadOnlyCollectionExtensions.cs`, `Core/StringLookAheadBuffer.cs`, `Helpers/Polyfills.cs`. The build does not need them.

## Changes made for VR Builder

- Namespace prefixed to `VRBuilder.Core.Serialization.Pef.ThirdParty.YamlDotNet`.
- Every type is `internal`, so nothing leaks out of the Core assembly.
- Nullable annotations are inside a `#nullable enable` context (the Core assembly compiles without nullable).

Every local change is marked in code with `VRB patch:`. The list:

1. `Core/CharacterAnalyzer.cs`, `IsBreak`: only CR and LF are line breaks (YAML 1.2, decision R10). U+0085, U+2028 and U+2029 are ordinary characters.
2. `Core/Scanner.cs`, `ReadLine`: CR LF folds to LF only; NEL is not a line break (R10).
3. `Core/Scanner.cs`, plain scalars: `isAliasValue` is decided once, on the scalar's first character. It was re-evaluated after every space, so `x *ax: q` lost its mapping separator.
4. `Core/Scanner.cs`, tabs in block context (`ScanToNextToken`, `ConsumeBlockTabs`): a run of spaces and tabs is consumed and checked without lookahead. A run before a comment, a line break or the end of input is blank white space. Otherwise a tab may not be indentation, and may not lead into "-" or "?" followed by white space. The run's position is remembered (`tabRunLine`, `tabRunIndex`).
5. `Core/Scanner.cs`, `FetchValue`: a mapping key that follows a tab on the same line is refused (compact mapping after a tab: "-<TAB>a: b", "? a" / ":<TAB>b: c").
6. `Core/Scanner.cs`, `CheckWhiteSpace`: inside a flow collection that is inside a block, a tab may not be the indentation of a continuation line (its column must be past the block indentation).
7. `Core/Scanner.cs`, quoted scalars: the same indentation rule for tabs on continuation lines. Plain scalars: the tab-indentation check exempts blank lines and comment lines (a line holding only white space, or white space and a comment, is blank, l-comment and l-empty); a tab that is indentation on a line with content is refused.
8. `Core/Scanner.cs`, comments (`IsCommentStart`, `FetchNextToken`): a '#' starts a comment only after white space or at a line start. A '#' that reaches token start is a syntax error.
9. `Core/Scanner.cs`, bookkeeping: `lineHasContent`, `previousCharacter` (set in `Skip` and `SkipLine`), `flowMappings` (a stack of flow collection kinds, pushed and popped with the flow level).
10. `Core/Scanner.cs`, simple keys: a key inside a flow mapping is not made stale by a line break (`SimpleKey.InFlowMapping`), and the value indicator is recognised after it (`{a<LF>: b}`), also after an explicit `?` key (`{? a<LF>: b}`). Keys in flow sequences keep the one-line rule (`[a<LF>: b]` stays a syntax error; `[? a<LF>: b]` is valid).
11. `Core/Scanner.cs`, quoted scalars: an escaped surrogate must be a high one followed by a low one. `\uD83D\uD83D` and `\uDE00\uD83D` are syntax errors, not U+FFFD.
12. `Core/AnchorName.cs` and `Core/Tokens/TagDirective.cs`: `RegexOptions.Compiled` removed, because it emits IL and does not work under IL2CPP.
13. `Core/Constants.cs`, `Core/Parser.cs`, `Core/Scanner.cs`: C# 12 collection expressions replaced for the C# 9 target.
14. `Core/AnchorName.cs` and `Core/TagName.cs`: `Empty` assigned `default` (CS0649 warning).
15. `Core/Parser.cs`, one `if`: `current!` for a null state the compiler cannot see (CS8602).
16. `#nullable enable` pragma added to the files that use nullable annotations (mechanical, no behaviour change).
17. `Core/Scanner.cs`, `ScanToNextToken` and the quoted-scalar white-space path (W8, reversed by W13, see Departures): inside a flow collection that is inside a block, a continuation line whose first token starts at a column not past the block indentation is `Syntax`, except a closing ']' or '}' (in `ScanToNextToken`) or a closing quote (in the quoted scalar) standing exactly at the block indentation. Content at or before the block indentation stays `Syntax` (`k: [<LF>a<LF>]`), and so does a closer less indented than the block. The root flow collection at column zero is exempt, because no block holds it.
18. `Core/Scanner.cs`, `FetchFlowEntry`: a ',' resets `flowCollectionFetched` and `flowScalarFetched`. Before, `[[a],:"a"]` skipped the ':' as the separator of a JSON-like key and read `"a"`; now `:"a"` is plain text (ns-plain-first, a plain-safe character after ':'). See also item 22, which applies the same flags to every token.
19. `Core/Scanner.cs`, `RemoveAllSimpleKeys` (used by `FetchStreamEnd` and `FetchDocumentIndicator`): a stream or document marker ends the possible simple keys of every flow level, not only the innermost. `FetchMoreTokens` and `FetchNextToken` fetch nothing after STREAM-END. Before, `k: {[` kept an outer flow-mapping key possible and the token queue grew without end (B1).
20. `Core/Scanner.cs`, `IncreaseFlowLevel`: a flow collection deeper than `PefLimits.MaxDepth` (128) throws one `SyntaxErrorException` before anything is pushed. Before, the walk over all simple keys on every token made 32 KB of nested `{` quadratic (B2).
21. `Core/Parser.cs`, `ParseFlowMappingKey` and `ParseFlowMappingValue`: entries of a flow mapping are separated by ',' only (ns-s-flow-map-entries). In `ParseFlowMappingKey`, a token other than ',' or '}' between entries is one `SemanticErrorException`. In `ParseFlowMappingValue`, after a key, a token other than ':', ',' or '}' is one `SemanticErrorException`. Before, `{"a" "b"}` read "b" as the value of "a", and `{a: [1] b: 2}` accepted "b" as a key. The scalar branch that gave that value is removed.
22. `Core/Scanner.cs`, `FetchNextToken` (C, D): the flags `flowScalarFetched`, `flowCollectionFetched` and `startFlowCollectionFetched` describe the previous token only. Every token ends them: the dispatch reads the previous values from locals that were captured and cleared before the dispatch, and only the token that sets a flag sets it again (a quoted scalar in flow, a flow collection end or start). Before, a flow collection end stayed set until a plain scalar, so `x: ['q']` then `y: 1` was refused (C), and `- [a]` then `- :b` lost the ':' (D). See also item 18, the ',' reset of the same flags.
23. `Core/Scanner.cs`, `FetchPlainScalar`'s caller (D): the plain scalar branch no longer skips a ':' after a flow collection as a separator. That ':' is text (`- [a]` then `- :b` reads ":b"). After a quoted scalar a plain scalar is still refused (`["a"b]`).
24. `Core/Scanner.cs`, the value indicator check (F2, [149] c-ns-flow-map-adjacent-value): after a JSON-like node in flow (quoted scalar or flow collection), a ':' is always the value indicator, even when another ':' follows. Before, `["a"::?]` was refused. The second ':' is then plain text when a plain-safe character follows (`["a"::?]` is `"a"` with value `:?`), and `["a":: b]` stays refused.
25. `Core/Scanner.cs`, `ScanFlowScalar` (W13): the closing quote of a quoted scalar may stand at the block's indentation. A quote at that column that starts an escaped `''` is content and still refused.
26. `Core/Scanner.cs`, `ScanPlainScalar`: the check that a continuation line in a flow collection is indented past the block throws a `SyntaxErrorException` with a message, not a bare `InvalidOperationException`. The refusal is the same (`k: [b<LF>a` is Syntax); the message now names the plain scalar. The position is the scanner's stopping point, as before.

Checked and not patched: lone surrogate escapes, NUL and other control escapes, and the 1024-unit implicit-key limit already behave as the plan requires.

## Known limits

- Intended: a tab-only line inside a multi-line plain or quoted scalar that continues is refused (YAML 1.2.2); a tab-only line after a value is blank.
- Indicator characters that cannot start a plain scalar (also `[@...]`) are accepted as text in flow. This covers `[%""]`, `[|]` and `[>]`.
- Intended refusal: `? a<LF> : b`. Production [191] l-block-map-explicit-value(n) starts with s-indent(n), so the ':' of an explicit entry stands at the column of its '?'; a ':' indented past it is not valid YAML 1.2.2 and stays refused. `? a<LF>: b` is valid.
- Intended refusal: `["a"<LF>:b]`. Production [155] c-s-implicit-json-key allows no line break before the ':' of a single pair in a flow sequence. In a flow mapping, `{"a"<LF>:b}` is valid ([148]) and is read.
- `{: a}` and `[: b]` are refused with a general message, not one that names the empty key.
- After a missing ':' in `{? [a] b}` only the missing separator is reported, not the complex key.
- Several errors are reported for one breach in `?<LF>: v` (three null errors instead of one), `[?]`, `{?}` and `? [~]`. Each is a correct refusal; the count is not minimised.
- Parser failures that follow a directive or character error are shown only after that error is fixed.
- The positions of a few bare parser failures (errors without a scanner error) are the parser's stopping point, not the start of the construct that failed.

## Departures

- W13 (reverses W8): a closing ']', '}' or quote at the enclosing block's indentation is read, `k: [<LF> a<LF>]`, `k: 'a<LF>'`, `- [a<LF>]`, `a:<LF>  b: [<LF>   x<LF>  ]`. This is a known departure from the literal YAML 1.2.2 production [197] s-l+flow-in-block(n), which needs the continuation at n+1. The content rule is unchanged: content at or before the block indentation is `Syntax` (`k: [<LF>a<LF>]`, and `a:<LF>  b: [<LF>  x<LF>  ]`, because `x` sits at the block indentation), and a closer less indented than the block is `Syntax`. The writer never writes a closer at the block indentation.
- Departs from spec 14.1 (decision W5): at most 1000 `Syntax` errors are reported per file, then one notice that more were left out.
