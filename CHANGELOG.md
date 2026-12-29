# Changelog

All notable changes to this project are documented here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres
to [Semantic Versioning](https://semver.org/spec/v2.0.0.html). Versions are derived from git tags
(`vMAJOR.MINOR.PATCH`) by [MinVer](https://github.com/adamralph/minver).

## [Unreleased]

### Added

- **`terse report` and `/terse-report`: report TerseSharp problems from your own sessions.** `terse report [--days 7]` reads the Claude Code sessions of the last days and terse's own call log, and writes a local report: a summary that holds only tool names, error names, versions and numbers, and a private evidence file that points into your sessions. It sends nothing. `/terse-report`, which `terse install --skill` now also installs and which only you can start, has your agent check that evidence, reproduce each problem on made-up code and write up to three drafts. `terse report submit` shows each draft in your terminal, lists issues that may already cover it, and opens it with the GitHub CLI only when you answer `y`; a number adds a one-line comment to that issue instead. A draft holding a user-folder path, an email address or something shaped like a key is refused, and one naming a scanned project warns first. Without a terminal `submit` refuses to run. An installed skill is updated by the next server start, as before. Covered by `Report_OverASessionAndALiveServersOwnLog_WritesAShareableSummaryAndPrivateEvidence`, `Submit_WithoutATerminal_IsRefusedSoAnAgentCannotSend`, `Summary_HoldsCountsAndNothingFromTheSession_WhileEvidencePointsIntoIt`, `RunAsync_WhenApproved_OpensExactlyTheTextItShowedAndArchivesTheDraft`, `Problems_ForPrivateText_NameItsKind` and `RefreshAsync_ForASkillInstalledBeforeTheReportSkillExisted_AddsTheReportSkill`.
- **The server keeps a small log of its own calls** in `~/.terse/calls`: tool, result code, version and duration, for 30 days, with no argument and no answer. It gives `terse report` numbers for every MCP client, not only Claude Code. `TERSE_CALL_LOG=0` turns it off. Covered by `Serve_LogsToolOutcomeVersionAndTimeAndNeverAnArgument_AndNothingWhenTurnedOff` and `Prune_DeletesOnlyFilesOlderThanThirtyDays`.
- **New policy rule `TERSE122 stringEquality`, `warn` by default: `==`, `!=` and `Equals` on two strings must name their comparison (I1101).** The fix line is `string.Equals(a, b, StringComparison.Ordinal)` and says the answer stays the same, because `==` is already ordinal. `"comparison"` picks another `StringComparison`. Tests against `null` or an empty string, two constants, patterns, `switch`, expression trees and queries are not reported. Covered by `Findings_ForAComparisonThatNamesNoRule_ReportsItWithTheExplicitCall` and `Findings_InsideAnExpressionTreeOrAQuery_IsSilent`.
- **New policy rule `TERSE123 cultureDefault`, `warn` by default: a text comparison or sort that silently follows the machine's culture (I1102).** It reports `StartsWith`, `EndsWith`, `IndexOf`, `LastIndexOf`, `Compare` and `CompareTo` without a comparison; `OrderBy`, `ThenBy`, `Order`, `List<string>.Sort()` and sorted collections of strings without a comparer; and `ToLower()`/`ToUpper()` used to compare. The fix names the ordinal form and says when the result can differ. Expression trees and queries are not reported. Covered by `Findings_ForACallThatTakesTheCulture_NamesItAndTheExplicitCall`, `Findings_ForTextSortedWithoutAComparer_OffersTheComparer` and `Findings_ForFoldedTextThatIsCompared_OffersOrdinalIgnoreCaseWithTheNote`.
- **`policy.analyzers` judges an edit with the SDK's and packages' own analyzers (I1097).** `{"policy":{"analyzers":{"CA1822":"reject","IDE0078":"warn"}}}` runs only the analyzers behind the listed ids, over the changed files before and after the edit, and reports what the edit introduced - also for a rule the project leaves hidden or off, which a build never shows. An id no referenced analyzer declares, one that is only reported when a whole compilation ends, and ids the 3 s budget left unjudged are named in a `NOTE policy` line. The culture and case rules stay silent inside a query. Covered by `ApplyAsync_ForAnIdThePolicyRejects_RollsTheEditBackWithTheAnalyzersOwnMessage`, `ApplyAsync_ForAnIdAlreadyInTheFile_ChargesOnlyTheMemberTheEditAdds`, `ApplyAsync_ForAFoldedCaseComparison_IsReportedInMemoryAndSilentInsideAQuery`, `ApplyAsync_ForIdsAnEditCannotJudge_NamesEachWithItsReason` and `IntroducedAsync_PastItsBudget_SaysHowManyIdsItDidNotJudge`.
- **Policy rules have groups (I1098).** `{"policy":{"groups":{"async":"reject"}}}` sets every rule of a topic, and the SDK analyzer ids that belong to it, in one line. The groups are `strings`, `async`, `exceptions`, `lifetime`, `values`, `dates`, `patternMatching`, `performance`, `modernApi`, `security`, `types`, `functional`, `frameworks`, `generators` and `bans`; `functional` and `bans` start `off`, the others `warn`. A rule's own entry beats its group, a rule may be written as a bare action (`"blockingWait":"off"`), and nothing new runs without a `policy` section. `terse install` and `terse serve` add the groups, not the new rules, to your home file; a server older than this one names `groups` as a key it ignores. A top-level `action` leaves `functional`, `bans` and the opt-in rules off. Covered by `Parse_WithAGroupAction_SetsItsRulesAndAnalyzersButNotAnOptInRule`, `Parse_WithARuleEntry_BeatsItsGroupEvenWhenTheGroupIsSetInANearerFile`, `Parse_WithNoPolicySection_RunsNoTopicAndNoAnalyzer` and `Render_WritesTheGroupsAndNoTopicRule`.
- **A policy rule never asks for code the project cannot compile (I1099).** Before a rule offers a newer syntax, a one-line sample of it is compiled with the project's own language version and references; before it offers a newer member, the member must exist in every target framework that compiles the file. Otherwise the rule offers the next form that does, or stays silent; `verbose=true` on the edit names what was skipped. Covered by `Compiles_AtCSharpSevenThree_AcceptsOnlyWhatThatVersionHas`, `Compiles_WhereTheFrameworkLacksATheCompilerNeeds_RefusesTheFeatureWhateverTheLanguage` and `Compiles_ForThisFrameworkAtItsNewestLanguage_AcceptsEveryFeature`.
- **The code policy flags exceptions that hide their cause (`exceptionShape`, `TERSE129`; `catchAll`, `TERSE130`, off by default) (I1105).** `exceptionShape` names an empty `catch` or `catch (Exception)`, a `throw new X(...)` in a `catch` that drops the caught exception although `X` has a constructor for it, an exception that is created and never thrown, `throw new Exception`, `SystemException` or `NullReferenceException`, `catch (NullReferenceException)`, and a `catch (Exception)` that wraps, logs or loops over the cancellation of a token parameter used in the `try`. A comment does not excuse an empty `catch`. `catchAll` flags every other unfiltered `catch (Exception)` that neither throws nor hands the exception on. Tests: `Findings_ForAnExceptionThatHides_NamesIt`, `Findings_ForALostCause_NamesIt`, `Findings_ForACaughtCancellation_NamesTheToken`, `Findings_ForAnUnfilteredCatch_NamesIt`.
- **The code policy flags exceptions used as normal flow (`exceptionFlow`, `TERSE131`) and, when you turn it on, failures thrown instead of returned (`errorsAsResults`, `TERSE155`, off by default) (I1136).** `exceptionFlow` names `Parse`, `ParseExact` or a dictionary indexer in a `try` that catches its failure and writes the `TryParse` or `TryGetValue` call, a `throw` caught by its own type in the same method, a catch-all that turns every failure of one call into a fixed value, and a `try`/`finally` that only disposes a local. `errorsAsResults` names a method that throws one of your own exception types; with `resultTypes` set it also names a dropped result and a `.Value` read that nothing tested, and with `boundaryPaths` set a `catch` outside those paths. Argument guards, broken invariants, `throw;`, constructors, overrides, framework interface members and `OperationCanceledException` stay legal. Tests: `Findings_ForAFailureWithATryForm_OfferIt`, `Findings_ForAThrowCaughtInPlace_NamesIt`, `Findings_ForACallWhoseEveryFailureIsOneValue_NamesIt`, `Findings_ForAFinallyThatOnlyDisposes_OfferUsing`, `Findings_ForAThrownOutcome_NamesTheMethod`, `Findings_ForAResultNobodyTests_NamesIt`, `Findings_ForACatchOutsideTheBoundary_NamesIt`.
- **New policy rule `blockingWait` (`TERSE124`): a thread that blocks on a task.** It finds `.Result`, `Wait()`, `Task.WaitAll`, `Task.WaitAny` and `GetAwaiter().GetResult()`. In an `async` body it also finds `Thread.Sleep` and any call whose type has a matching `Async` method, and it names the `await` to write. It is silent when the task was awaited before on the same path, was in an awaited `Task.WhenAll` or `Task.WhenAny`, is tested with `IsCompletedSuccessfully`, or is the argument of a `ContinueWith` callback, and for `MemoryStream`. Tests: `Findings_ForABlockedTask_NamesItAndTheAwait`, `Findings_ForASynchronousCallInAnAsyncBody_NamesTheAsyncForm`, `Findings_ForAMemberThatCannotSimplyBecomeAsync_NamesAFixThatCompiles`, `Findings_ForATaskKnownToBeComplete_IsSilent` (I1103).
- **New policy rule `asyncShape` (`TERSE125`): async code that loses work or exceptions.** It finds an `async` lambda given to a delegate that returns `void`, `StartNew(async ...)` whose inner task is lost, `using` on a task, a task returned out of `using`, `return null` where a task is promised, `await x?.FooAsync()`, a task dropped in synchronous code, `new Task(...)`, and a `TaskCompletionSource` without `RunContinuationsAsynchronously`. `asyncVoid` (`TERSE108`) no longer flags an event handler, an override or an explicit interface member, which must return `void`. Tests: `Findings_ForAnAsyncLambdaNobodyCanAwait_NamesTheDelegate`, `Findings_ForAResourceThatEndsBeforeItsTask_NamesBoth`, `Findings_ForATaskThatIsNullDroppedOrCold_NamesTheReplacement`, `Inspect_ForAnAsyncVoidWhoseSignatureIsForced_ReportsNothing` (I1104).
- **New policy rule `cancellationToken` (`TERSE126`): a token in reach that is not passed on.** It finds the token in a parameter, a local, a field, `source.Token`, a property of a parameter or `RequestAborted`, also from a lambda, and names the argument to add; a linked token comes before its original. It also finds `await foreach` without `WithCancellation` and a token that lands in a `params` list as a value. It is silent in `finally`, `catch` and `Dispose`. Two rules are off by default: `acceptToken` (`TERSE127`) asks an `async` method with no token in reach to take one, and `explicitNoToken` (`TERSE128`) flags `None` or `default` while a token is in reach. Tests: `Findings_ForATokenThatIsNotPassedOn_NamesTheTokenInReach`, `Findings_ForATokenHeldByAMember_NamesIt`, `Findings_ForATokenThatDoesNotArrive_NamesTheCorrectCall`, `Findings_ForAnAsyncMethodThatCannotBeCancelled_AsksForTheParameter`, `Findings_ForAnExplicitNoToken_NamesTheTokenInReach` (I1131).
- **New code policy rule `ignoredOrWrongValue` (TERSE136).** It names a dropped result of a text, date, time or `Immutable*` call, an integer division that becomes a `double`, `float` or `decimal`, a `double` or `float` constant with more digits than the type holds cast to `decimal`, a collection changed by the `foreach` that reads it, `IndexOf(...) > 0` for a word, a `Path.Combine` part that starts with a separator, `==` between a span and a string, and a second `OrderBy`. A deliberate `_ =`, row and column math, a separator such as `IndexOf('=') > 0`, a loop that leaves after the change and `Dictionary.Remove` stay silent. Covered by `Findings_ForADroppedResult_NameTheCallAndTheAssignment`, `Findings_ForALostFraction_NameTheTypeThatCameTooLate`, `Findings_ForACollectionChangedInItsOwnLoop_NameIt` and `Findings_ForACallThatMeansSomethingElse_NameWhatItDoes` (I1107).
- **New code policy rule `suspiciousCode` (TERSE137), taken from shapes found in 578 merged bug fixes of public .NET repositories.** It names a `First()`, `Single()`, `Last()` or dictionary lookup tested for `null`, a value used on the line before its null test, `Remove` then `Add` on a static table, one `StringBuilder` filled by both process output handlers, an unsigned loop bound that wraps, an `int` product compared with a `long`, the same expression on both sides, `Equals` and `GetHashCode` that disagree, swapped arguments, X and Y that get the same value, a broken format text and a `Task` passed to a log call. Covered by `Findings_ForANullTestThatCannotHelp_SayWhy`, `Findings_ForAThreadOrRangeSlip_NameTheMoment`, `Findings_ForTheWrongNameOfAPair_NameBoth` and `Findings_ForATextThatPrintsSomethingElse_SayWhat` (I1130).

### Changed

- **Response format: a lookup or an edit names the lines in a source file that no loaded project compiles (I1093, #30).** A file left out by a condition, such as `<Compile Remove="Extra.cs" />` for Debug only, was not searched and nothing said so. `find_usages`, `find_usages impact=true`, `find_implementations`, `get_symbol usages=true` and an empty `search_symbols` now add `HEURISTIC 1 line(s) name Open in a file no loaded project compiles: src/App/Crate.Release.cs:5 - not searched; ...`, and an edit that renames, removes or changes the signature of a member adds the same line as a `WARNING`. A name in a comment or a string is not counted. The file must lie in the folder of a loaded project. A file the project never compiles is named too. Covered by `LookupsAndEdits_OfAMemberAFileThisBuildLeavesOutNames_NameItsLine` and `FindUsages_InTheBuildThatCompilesTheFileAnotherLeavesOut_CountsItsCallAndAddsNoNote`.
- **Response format: `diff_symbols` prints short names, as outlines do (I1089).** `M:Trading.OrderBook.Remove(Trading.Order)~System.Boolean` is now `OrderBook.Remove`; an overload keeps its parameter list. A name that would not resolve to that one declaration keeps its documentation id. `ids=full` prints documentation ids for all of them. Covered by `DiffSymbols_PrintsShortNames_ThatResolveToTheSameDeclarationAsTheirDocumentationIds`, `DiffSymbols_ForANameAnotherNamespaceAlsoDeclares_KeepsTheDocumentationId`, `DiffSymbols_WithAnUnknownIdsValue_IsRefusedNamingBothValues` and `DiffSymbols_OverEveryMemberOfTheWidestType_CostsAtMostThreeQuartersOfTheDocumentationIds`.
- **Response format: policy warnings of one rule in one file share one line (I1100).** The line carries every position, the `fix:` text follows once per rule and session, and an edit prints at most 12 lines and counts the rest. A single finding keeps the line it had. Covered by `Lines_ForOneRuleInOneFile_AnswersOneLineCarryingEveryPositionAndTheFixOnce`, `Lines_ForOneFinding_KeepsTheLineItAlwaysHad`, `Lines_PastTheCap_CountsWhatItDidNotPrint` and `Lines_ForTheSamePositionFoundInTwoTargets_PrintsItOnce`.

### Fixed
- **A lookup no longer writes to a file you saved outside terse (#35, I1090).** After an external save the server read the new text and wrote it back. A file that was not UTF-8 lost its accented characters, a second save made at that moment could be undone, and the write time moved. The text is now taken in without touching the file. Covered by `SyncAsync_ForASaveThatIsNotUtf8_KeepsEveryByteAndReadsTheAccent`, `AbsorbAsync_WhenTheFileIsSavedAgainAfterTheLastCheck_KeepsTheNewerSaveAndReadsItNext`, `SyncAsync_ForAnExternalSaveOfALoadedText_NeverMovesTheWriteTime` and `ALookup_AfterAnExternalSaveThatIsNotUtf8_LeavesTheFileAsItWasSaved`.
- **An edit keeps the encoding of a file that is not UTF-8 (#35).** `edit_text` on a Windows-1252 file wrote `?` or U+FFFD in place of its accented characters. Such a file is now read and written in the machine's own code page, or Windows-1252 where there is none, and `read_text` shows its characters. An edit that adds a character the encoding cannot store is refused with `ERROR InvalidArgument` and nothing is written. Covered by `EditTools_OnAFileThatIsNotUtf8_KeepItsBytesAndRefuseACharacterItCannotStore`, `EditText_OnATextFileThatIsNotUtf8_KeepsItsBytesAndRefusesACharacterItCannotStore`, `SyncAsync_ForTheSameTextSavedInAnotherEncoding_HoldsTheNewEncoding`, `TryApplyAsync_AfterAnExternalSave_WritesTheEditAndUndoesToTheSavedText` and `Detect_ForBytesThatAreNotUtf8_NamesAnEncodingThatWritesTheSameBytesBack`.

- **`rename_symbol` and `change_signature` no longer break the other of Debug and Release without a word (#34).** The copy they check that build with swapped `DEBUG` and `RELEASE` and kept every other constant of the loaded build. With a constant that only Release defines, a line of another type could be rewritten. The constants now come from the project file, evaluated for the other configuration, so a call under such a constant is rewritten too. If a project cannot be evaluated, its lines stay as they were with the `WARNING`. An edit is also refused for those lines when it compiles but a call would reach another member than before. Covered by `RenameSymbol_OfACallAConstantOfTheOtherConfigurationRedirects_LeavesItAndRewritesTheOneThatConstantCompiles`, `ChangeSignature_OfACallAConstantOfTheOtherConfigurationRedirects_LeavesThatCallAlone`, `RenameSymbol_WhenACallOfTheOtherConfigurationWouldReachAnotherMember_LeavesItAndWarns`, `Merged_TakesTheConstantsTheOtherConfigurationEvaluatesAndKeepsWhatTheBuildAddsItself` and `Framework_IsReadOnlyFromTheSuffixAMultiTargetedProjectCarries`.
- **A `retryWith=` token finds its own workspace (I1083).** With two trees of one repository loaded, a replay without `workspace=`, or with a name both trees share, answered `AmbiguousWorkspace`. It now lands in the workspace the token was issued in, and the answer names it. A `workspace=` that means another tree is still refused, naming both roots. Covered by `ARetryToken_WhileTwoTreesOfOneNameAreLoaded_LandsWhereItWasIssuedAndSaysWhere` and `Owner_ForATokensRoot_NamesItsSolutionOnlyWhereTheHintDoesNotContradictIt`.
- **A call that names an evicted solution loads it again (I1139).** When the workspace limit had unloaded a solution, the next call naming it answered `WorkspaceNotFound`. It now loads that solution again with the target framework and configuration it had, and the answer says so. The solution that holds the server's own directory is evicted last. When `workspace=` still matches nothing or several solutions, `edit_text`, `write_text`, `replace_symbol`, `replace_symbol_body` and `add_member` hold what you sent behind a `retryWith=` token. Covered by `ANameOfAnEvictedSolution_LoadsItAgainAndSaysSo`, `TheSolutionOfTheServersOwnDirectory_IsEvictedLast`, `ARefusedWorkspaceName_HoldsThePayloadBehindAToken` and `RestoredAsync_OfAnEvictedSolution_LoadsItWithTheAxesItHadAndNamesBothEvictions`.
- **The note about a worktree name that matches several solutions prints once (I1084)**, and again only when the name means another solution. It was printed under every answer. `TERSE_OFFERS=always` keeps it on every answer. Covered by `AWorktreeNameTwoSolutionsShare_IsExplainedOnceAcrossTools` and `Changed_WhenRemembered_IsTrueOncePerTopicAndAgainOnlyWhenItsValueMoves`.
- **A file deleted after an interrupted add no longer stays in the workspace.** When MSBuild's build host dropped the call that adds a file (`rename_symbol renameFile=true`, `move_type_to_file`, `extract_interface`, a new file of `write_text`), the workspace could keep the new document. Deleting that file outside terse was then not noticed, so the next edit was refused with `CS0101` for a type that was no longer on disk. The workspace now reloads. It is the likely cause of one failed rename test on the Windows CI leg of `c433512`; that run did not record the dropped call itself. Covered by `SyncAsync_ForADeletedFileAnInterruptedAddLeftInTheWorkspace_AsksForAFullReload` and `SyncAsync_AfterAnApplyThatThrewHalfway_NoticesTheDeletedFileWithoutAnyFileEvent`.
- Tests: the `ConditionalServer` fixture builds under the real path of the temp folder (I1094). On macOS that folder is behind a symlink, where a .NET restore can write one project's files twice at once and fail.
- Tests: the E2E servers no longer inherit `CLAUDE_CONFIG_DIR`. With it set, a server started by a test refreshed the skill in the developer's own Claude Code configuration with the one under development.
- **`build` and `run_tests` run `dotnet` on the real path of a solution opened through a symlinked folder (I1096).** Through the link, a .NET restore could write one project's files twice at once and fail. Paths in the answer stay relative to the folder you opened; the `command:` line shows the real path. Covered by `Build_OfASolutionBehindALinkedFolder_RunsOnTheRealPathAndNamesFilesFromTheOpenedRoot`, `From_ForARootBehindALinkedParent_RunsOnTheRealPathAndAnswersInTheOpenedOne` and `Parse_ForAFrameUnderTheRealPathOfALinkedRoot_IsRelativeToTheOpenedOne`.
- **Response format: a build error without a code is listed as an error (I1096).** `NuGet.targets(200,5): error : The file ... already exists` was answered with `0 diagnostics` and the end of the build output. Covered by `Diagnostics_ForAnErrorWithoutACode_ListsIt`, `Diagnostics_ForOrdinaryOutputNamingAnError_ListsNothing` and `RenderBuild_ForAnErrorWithoutACode_CountsItAndDropsTheOutputTail`.
- **`gate` and `analyze baseRef=` no longer report a whole-type count that did not grow (I1088).** Changing only a type's header line, for example adding `partial`, listed its method, field, dependency and repeated-text counts as new, so `gate` answered `FAILED`. Covered by `Gate_ForATypeHeaderChangedAlone_CountsItsUnchangedCountsPreExistingAndReportsAGrownOne`, `Held_KeepsOnlyWhatIsNoWorseThanBefore` and `Held_ForTwoPartsOfOneType_ComparesWithTheSmallerSoAGrownPartIsNeverHidden`.
- **Response format: a `write_text` dry run that would be rolled back now prints its `retryWith` token (I1087).** The remedy named the token and none followed, so the content had to be sent again. A preview only the code policy would reject still prints none. Covered by `WriteText_ADryRunThatWouldBeRolledBack_HoldsItSoTheReplayWithTheNamedImportLands`, `WriteText_ABatchDryRunThatWouldBeRolledBack_HoldsEveryFileSoTheReplayPreviewsAsLanding` and `Previewed_ForWriteText_NamesOnlyParametersWriteTextDeclaresAndNeverAnotherTool`.
- **`write_text` keeps the line endings you send for a new file outside the workspace, and for a new `.sh` file (I1095).** Both took the ending of the loaded solution file, so on Windows a shell script sent with `\n` landed with `\r\n` and `bash` refused it. In the workspace an `.editorconfig` `end_of_line` now decides for a `.sh` file; every other new file takes the workspace's ending as before. Covered by `WriteText_ANewFileOutsideTheWorkspace_KeepsTheLineEndingsItWasSent`, `ANewShellScriptInTheWorkspace_TakesTheEndOfLineEditorConfigDeclares` and `ChooseAsync_ForAShellScriptNoEditorConfigGoverns_KeepsTheEndingOfTheContent`.
- **The guard runs an `&&` chain without the replaced reads that follow it (I1085).** `git add a && git commit -F - <<'EOF' ... EOF`, then `git show --stat HEAD | tail -4; git status` on a new line, was denied whole, so the message had to be sent again. The chain now runs exactly as written and the reads are named as calls to make. Another command after them, a pipe into `tee`, a redirect or an `&&` left open at a line end still denies it whole. Covered by `Guard_ForReadsAfterAWholeAndChain_RunsTheChainUnchangedAndSaysTheReadsDidNotDependOnIt` and `Guard_ForAnAndChainFollowedByMoreThanPlainReadsOrLeftOpenAtALineEnd_StillDeniesItWhole`.
- **The guard reads `&>` and `&>>` as one redirect (I1091).** It took the `&` for a background sign and listed `> x.txt` as a command to run, which would have emptied the file. Covered by `Routing_ForABlockThatPassesAReplacedReadOn_NamesTheWholeBlockAndNeverSaysToRunItWithoutTheRead` and `Guard_ForABatchWithAPlainRedirect_StripsTheReplacedPipelinesAndRunsTheRest`.
- **A denied loop or `if` block no longer loses its other commands (I1092).** The guard now names the replaced read and says to re-issue the command without it, as it already did for `{ ... }`, and to keep a condition the read stood in. Covered by `Routing_ForAScriptTooLongOrTooEntangledToList_NamesOnlyWhatToLeaveOut` and `Routing_ForAGroupAroundAReplacedRead_NeverListsABracketAsACommand`.
- **The guard lets a shell write create .NET files outside every solution (I1124).** It runs when the only path it names is a target with no solution or project in its folder or above. A command that also reads source, a target behind an unknown variable, and a folder that already holds a project are still denied. Covered by `Guard_ForAShellWriteOfDotNetSourceOutsideEveryDotNetTree_AllowsIt`, `Guard_ForAShellWriteThatReadsSourceOrMayLandInADotNetTree_StillDeniesIt` and `Guard_ForAShellWriteBesideAScratchProject_DeniesItAndNamesWriteText`.
- **A naming pattern that is too slow to answer says so (I1086).** A `.terse.json` naming expression that passed its 1 s limit was read as no violation. The name is now reported as not judged, always as a warning. Covered by `Inspect_ForANameThePatternCannotJudgeInTime_SaysSoInsteadOfPassingIt`.

## [0.91.0] - 2026-12-28

### Added

- **`load_workspace configuration=Release` loads every project at that configuration (#30)**, so lookups and edits answer for the code only that build compiles. It is printed as `configuration=`, a reload keeps it, and so does the reload after a locked build. `reload=true` beside `targetFramework=` or `configuration=` now applies them; it used to ignore `targetFramework=`. The `config-mapping` check compares against each project's default configuration, so it is skipped when you choose one. Covered by `LoadWorkspace_WithAConfiguration_AnswersForTheCodeThatConfigurationCompilesAndKeepsItAcrossAReloadAndABuild`, `LoadAsync_AfterTheServersOwnUnloadForALockedBuild_KeepsTheConfigurationAndAnExplicitLoadDoesNot` and `Over_KeepsThePreviousValueOfWhatIsNotGiven`.

### Changed

- **Response format: a lookup or an edit names the lines it cannot see, because they sit under an `#if` this load does not compile (#27, #30).** `find_usages`, `find_usages impact=true`, `find_implementations` and `get_symbol usages=true` add `HEURISTIC 1 line(s) name Run under an #if this load does not compile (loaded: NET10_0 DEBUG): Demo/Split.cs:6 - not searched; ...`. An edit that renames, removes or changes the signature of a member adds the same line as a `WARNING`, dry run included, whichever tool makes it; an edit of a body only does not. A line another loaded framework compiles is never named, and neither is a match in a comment or in the text of a string; code inside an interpolated string is. Operators and indexers are not named. The first lookup after a load reads every source file that could name the symbol, about a second more on 3 000 files; later ones reuse it. An outline names the configuration beside the framework it answered for. Covered by `LookupsAndEdits_OnAOneFrameworkLoad_NameTheLineTheOtherFrameworkCompiles`, `Lookups_OnADefaultLoad_NameTheLineOnlyReleaseCompiles`, `ReplaceSymbol_OfAMemberAnInactiveLineNames_WarnsOnlyWhenItsSignatureChanges`, `Names_ListsIdentifiersOfInactiveBranchesOnly_NeverCommentsOrStrings`, `Names_InsideAnInterpolatedString_ListsTheCodeAndNeverTheText`, `Between_NamesOnlyTheDeclarationsACallerCanSeeChange` and `Between_ConfinesAMemberToItsFileOnlyWhenNoOtherFileCanNameIt`.
- **`rename_symbol` and `change_signature` also rewrite the calls only the other of Debug and Release compiles (#30).** A default load is Debug, so a call under `#if !DEBUG` or `#if RELEASE` was left as it was, with a `WARNING` to edit it by hand. The edit now also runs over a temporary copy of the solution with `DEBUG` and `RELEASE` swapped, and takes from it only the lines the loaded build does not compile. A line is rewritten only when that copy resolves it to the same symbol and the edit adds no error to the projects it changes there; otherwise every such line stays as it was and keeps the `WARNING`. The copy is made only when such a line exists, and nothing of it stays loaded. A line under another symbol, for a target framework that is not loaded, or a call whose own target needs a package or constant only the other configuration's project file adds, still keeps the `WARNING`, and so do the other edit tools. Covered by `RenameAndChangeSignature_OnADefaultLoad_RewriteTheCallsOnlyReleaseCompiles`, `LookupAndRename_OfAMemberOnlyReleaseCodeNamesElsewhere_NameThatLineAndRewriteIt`, `RenameSymbol_OfACallNeitherConfigurationCompiles_RewritesTheReleaseOneAndWarnsForTheOther`, `RenameSymbol_ToANameTheOtherConfigurationDeclares_LeavesThatCodeAndWarns`, `RenameSymbol_WhenAnotherFileOfTheOtherConfigurationDeclaresTheName_LeavesThatCodeAndWarns`, `Symbols_SwapsDebugAndReleaseAndHasNoAnswerForAnyOtherBuild` and `CompilingAsync_KeepsOnlyTheFilesWhoseLineTheOtherConfigurationCompiles`.
- **Response format: `search_symbols` names the lines under an inactive `#if` when no source declaration matches (I1078).** A member declared only for Release, or for a framework that is not loaded, answered a bare `0 symbols`. The answer now ends with `HEURISTIC 1 line(s) name NotDebug under an #if this load does not compile (loaded: NET11_0 DEBUG): src/App/Calls.cs:7 - not searched; ...`, one line per name of `queries=` that matched nothing. `scope=` and a directory `path=` narrow it. The name is matched as a substring, without CamelHump, and a line that only uses the name is listed too. Covered by `SearchSymbols_ForAMemberOnlyReleaseCompiles_NamesItsLineInsteadOfABareZero` and `SimpleName_KeepsTheLastSegmentWithoutParametersOrTypeArguments`.
- **Response format: `get_diagnostics path=` refuses a path that names no document (#26)** with `ERROR DocumentNotFound`, as `analyze` does. It answered `0 diagnostics`, so a typo read as a clean file. Covered by `GetDiagnostics_ForAPathThatNamesNoDocument_IsRefusedNamingIt`.
- **Response format: one space after the closed tag in the last seven places that wrote two (I1072)**: the XAML and Razor markup lines of `find_usages`, its `impact=true` XAML lines, `xaml_bindings`, `razor_bindings`, `xaml_localization`, and the note under every text search, which now reads `HEURISTIC text match`. `Card.razor:7  EXACT  event  button ...` is now `Card.razor:7  EXACT event  button ...`. The two spaces that end a path, a kind or an element name stay. Covered by `MarkupUsageBindingAndUidRecordsAndTheSearchNote_WriteOneSpaceAfterAClosedTag`, `RazorBindings_ResolvesHandlersAndBindTargets` and `FindUsages_ReportsAComponentUsedInMarkupAtItsRazorLine`.
- **Response format: a `write_text` dry run no longer echoes a new file (I1070).** Previewing a file that does not exist yet used to print back every line you had just sent. It now answers `<path>  new file  lines=N` with the same compile verdict, errors and policy notes; `verbose=true` prints the text. Overwriting an existing file and restoring one with `ref=` still show the diff. Covered by `WriteText_DryRunOfNewFiles_AnswersOneLinePerFileAndTheTextOnlyWithVerbose`, `WriteText_DryRunOfSixNewFiles_CostsUnderATenthOfTheVerboseDiff`, `WriteText_DryRunOfANewFileThatWouldBeRolledBack_NamesTheErrorAndNotTheText`, `WriteText_DryRunOverAnExistingFile_KeepsTheDiff` and `WriteText_DryRunRestoringADeletedFileFromARef_KeepsTheTextTheCallerNeverSent`.
- **A long denied script answers in one line instead of listing every fragment (I1082).** A denied command listed each unreplaced statement one by one, with the leading `cd` repeated on each, and could print halves that cannot run, such as `cd web && }` or `f() { npm run a`. When more than 5 statements remain, or one of them cannot run on its own, the guard now names only the replaced part and says to re-issue the command without it, everything else unchanged. A `{ ... }`, `( ... )` or loop that passes the replaced output on to another command or a file is named whole, because running it without that output would write a wrong file. Up to 5 runnable statements are still listed. Covered by `Routing_ForAScriptTooLongOrTooEntangledToList_NamesOnlyWhatToLeaveOut`, `Routing_ForABlockThatPassesAReplacedReadOn_NamesTheWholeBlockAndNeverSaysToRunItWithoutTheRead`, `Routing_ForAGroupedReadPipedOn_NamesItWithBothBrackets`, `Routing_ForFiveUnreplacedSegments_StillListsEachOfThem` and `Routing_ForAGroupAroundAReplacedRead_NeverListsABracketAsACommand`.
- **`workspace=` no longer matches a fragment of a loaded solution's path (#32).** With only `fix-123` loaded, `workspace=fix-12` was answered from `fix-123`, and `rename_symbol` changed that checkout and reported success. A hint now names a solution by its path, file name or stem, by its worktree or folder name, by the path of its folder or of its checkout, or by the last folders of its path (`fix-123/src`). Anything else answers `ERROR WorkspaceNotFound`, with the `load_workspace` call when a checkout beside the loaded one, or a path you give, holds a solution at its top or in the same place as the loaded one. **A partial name that used to work is refused.** `unload_workspace` takes the folder path too. Covered by `AHintNamingACheckoutThatIsNotLoaded_IsRefusedInsteadOfAnsweredByOneWhoseNameStartsAlike`, `Matched_ForAName_AcceptsWholeNamesAndTrailingFoldersOnly` and `Matched_ForARootedPath_AcceptsTheSolutionAndItsFolderOnly`.
- **Response format: a `load_workspace` that unloads another solution says which one (#32)**: `unloaded <path>, the least recently used - at most 4 workspace(s) stay loaded ...`. It used to happen silently. A call that names the unloaded one is refused with the `load_workspace` call that brings it back. Covered by `LoadWorkspace_OfAPathTheLimitEvicted_NamesWhenAndByWhichLoad`.

### Fixed
- **`find_usages` on a constructor counts the calls written as `new(...)` without the type name (#33).** They were left out without a word, so a constructor called only that way answered `0 usages in 0 files`. `find_usages impact=true`, `get_symbol usages=true` and the check `delete_symbol` makes had the same gap. The usages of the type itself stay as they were: only the places that name it. Covered by `Usages_OfAConstructorCalledWithoutItsTypeName_CountEveryWrittenCall` and `FindUsages_OfAType_StillCountsOnlyThePlacesThatNameIt`.


- **A second edit of a multi-targeted file no longer undoes part of the first (#31).** Each target framework holds its own copy of a file. An edit changed only the branches each copy compiles, the file on disk got all of them, and the copies in memory did not; the next edit then wrote the old lines back and reported success. Every copy now gets the merged text before anything is compiled, compared or written, so the diff, the compile gate, the file and the next edit agree. An edit through one framework's copy is therefore also compiled for the others, and is rolled back when it breaks one of them. Covered by `RenameSymbol_ASecondTimeInTheSameFile_KeepsWhatTheFirstRenameWroteInEveryBranch`, `ReplaceSymbolBody_WithCodeEitherFrameworkCannotCompile_IsRolledBack`, `Merged_ForEditsInDifferentPlaces_KeepsBoth`, `Merged_ForTheSameEditTwice_AppliesItOnce`, `Merged_ForEditsThatDisagreeAboutOnePlace_TakesTheFirstAndNeverMixesThem` and `AlignedAsync_WhenOneCompilationsCopyChanged_GivesEveryCopyThatTextAndListsThemAll`.
- **`cleanup` keeps a `using` that any target framework needs.** It judged the file from one framework's copy and removed the directive for all of them, so the other framework's build failed. Covered by `Cleanup_OfAUsingOneFrameworkNeeds_KeepsItAndStillRemovesTheOneNoneNeeds`.
- **A rename preview shows every `#if` branch it will change (#25)**, and `changedLines=` counts them all, in the preview and in the applied answer. Covered by `RenameSymbol_OverAFileSplitByFramework_PreviewsAndAppliesEveryBranch`.
- **`find_implementations` finds implementations whichever framework the declaring project lists first (#23).** It searched from one framework's copy of the type, so a project built against another copy was missed and the answer was a confident `0 implementations`. Derived classes, overrides and the `implementations=` count of `get_symbol usages=true` had the same gap, and so did the list of projects that would recompile in `find_usages impact=true`. Covered by `FindImplementations_WhenTheDeclaringProjectListsAnotherFrameworkFirst_FindsTheImplementationOnce`.
- **`find_usages impact=true` and `get_symbol usages=true` count each place once (#29)**, as `find_usages` does. A project with two target frameworks was counted four times over. Covered by `GetSymbolUsagesAndImpact_OverAMultiTargetedProject_CountWhatFindUsagesCounts`.
- **`restore=missing` is no longer reported for a restored project whose `obj` is somewhere else (#24)**: the artifacts layout, `ArtifactsPath` or a custom `BaseIntermediateOutputPath`. The place is read from the project's own `ProjectAssetsFile`, so the warning now means what it says there. Covered by `LoadWorkspace_WithTheArtifactsLayout_LooksForTheAssetsWhereThatLayoutPutsThem`.
- **The first file saved after a load is in the next answer (#28).** The first file event a process receives is slow, so a lookup sent right after the save could answer from the old text: 29 of 30 fresh servers did, on the reporter's solution. While the solution loads, the server now receives one event from a temporary folder of its own, and nothing is written into your tree; 0 of 20 were stale after that. Covered by `TheFirstExternalSaveOfAProcess_IsInTheAnswerOfALookupSentRightAfterIt` and `LoadAsync_WithTheWatcherOn_ReturnsOnlyOnceThisProcessHasHandledAFileEvent`.
- **`gate` also checks the XAML files that reference a resource key you removed (I1071).** Over the changed files, or over a folder that also holds C#, it validated only the XAML files you had changed. If you deleted or renamed a key in one file, a reference to it in a file you had not touched was missed, and the failure showed only when you named that file. Such a file is now validated too: it counts in `validated=N`, and the verdict is `FAILED` with the unresolved reference. A folder scope adds only files inside that folder. A key that another XAML file still declares adds nothing, and neither does a changed file whose old text git cannot give or that does not parse. While any XAML file in the tree does not parse, no file is added, because unresolved references are not reported then. Covered by `Gate_OverChangedFilesOrAFolderHoldingCSharp_AlsoValidatesTheUntouchedFileThatReferencesALostKey`, `Gate_ForAKeyThatMovedToAnotherDictionary_ValidatesOnlyTheTwoChangedFiles`, `DeclaredAsync_WhenOneFilesTextAtTheRefCannotBeReadOrParsed_NamesOnlyTheKeysOfTheOther` and `DeclaredAsync_WithNoWayToReadTheRef_NamesNoKey`.
- **`search_regex` answers `ERROR Timeout` when an expression takes too long, and names the file it stopped in (I1069).** An expression with `$`, a lookaround or a back-reference has 2 seconds per match. Past that, the answer was `ERROR Internal ... this is a server defect` with `root=`, and `ERROR InvalidArgument` with advice about ids and paths inside a workspace. It now gives the expression, the limit and the file, says that no match is shown because the search stopped, and tells you to simplify the expression or leave that file out with `glob=` or `exclude=`. Covered by `SearchRegex_WhenTheExpressionOutlastsItsLimitInsideTheWorkspace_AnswersTimeoutNamingTheFile` and `SearchRegex_WhenTheExpressionOutlastsItsLimitInOneFileUnderRoot_ShowsNoMatchFromTheOthersAsIfComplete`.
- **A dropped call to another project's `async` method is now judged as a build judges it in `unsafe` code and for awaitable sequences (I1076).** Inside an `unsafe` block, member or type, such a call was reported as `CS4014` although a build reports it only at `LangVersion` `preview`; it is no longer reported below `preview`. The body of an iterator is still judged as safe code from C# 13 on, as the compiler does. In code that declares its own usable `GetAwaiter` extension for `IAsyncEnumerable<T>`, a dropped call returning one was not reported although a build reports it; now it is. Covered by `CompilerAsync_ForADroppedCallInAnUnsafeContext_ReportsItOnlyWhereTheBuildDoes`, `CompilerAsync_ForADroppedAsyncSequence_ReportsItOnlyWhereAGetAwaiterMakesItAwaitable` and `CompilerAsync_ForADroppedCallInTopLevelStatements_ReportsWhatTheBuildReports`.
- **A denied command no longer tells you to run a later pipeline stage without its input (I1066).** For `git add a && git diff --cached | sort -o snap.txt` the guard answered "re-issue ... `git add a && sort -o snap.txt`", which would have written an empty file. The pipeline is now named whole, as one part whose later stages you do from the call's answer, and only `git add a` is listed to run. A `while ... done` or `{ ... }` fed by the replaced command is handled the same way. Covered by `Routing_ForAPipelineWhoseReplacedReadFedAnotherCommand_NamesItWholeAndNeverItsLaterStageAlone`.
- **A `;` batch no longer loses a file write when the guard strips a replaced read (I1067).** `npm test; git diff --cached | sort -o snap.txt` ran as `npm test` and `snap.txt` was never written. A batch whose replaced read is piped into anything but a stage known to only print (`sort -o`, `tee`, `sed -i`, `git apply`, `sh`, `xargs`, `python`, `awk` with a redirect) is now denied whole and names both the call and what is left to run, as an `&&` chain already did. Stages that only print, and a plain `>` redirect, are stripped as before. Covered by `Guard_ForABatchWhoseReplacedPipelineWritesThroughALaterStage_DeniesItWholeInsteadOfDroppingTheWrite` and `Guard_ForABatchWhoseReplacedPipelineOnlyPrints_StillRunsTheRestWithoutIt`.
- **A `write_text` batch retry adds each import only where it is used (I1068).** Retrying a rolled-back `files=` batch with `usings=` used to add every namespace to every held `.cs` file, which left unused imports in the others. Each namespace now lands only in the files that use it, as `edit_text edits=` already did. An import you wrote yourself is kept, a namespace no file uses still lands in all of them, and a one-file retry is unchanged. The rollback's remedy says so. Covered by `WriteText_RetryingABatchWithUsings_AddsTheImportOnlyToTheFileThatUsesItAndKeepsTheCallersOwn` and `WriteText_RetryingABatchWithAnImportNoFileUses_LandsItInEveryFileAsEditTextDoes`.
- **An old `obj/project.assets.json` no longer hides a missing restore (I1081).** After a project moved to the artifacts layout, to `ArtifactsPath` or to a custom `BaseIntermediateOutputPath`, the file left in `obj` still counted as restored, so `restore=missing` stayed silent although the new place was never restored. A project that builds outside its own `obj`, or in `obj/<project name>`, is now judged by the file its own `ProjectAssetsFile` names, in `load_workspace` and `workspace_status`. A project that builds in `obj` is checked as before, with no extra evaluation. Covered by `LoadWorkspace_WithAnOldAssetsFileLeftInObj_ReportsTheNewLayoutMissingUntilItIsRestored`, `LoadWorkspace_WhenOnlyTheIntermediateOutputMoved_StillFindsTheAssetsInObj` and `UsesDefaultFolder_IsTrueOnlyWhenTheBuildWritesUnderTheProjectsOwnObj`.
- **A saved file is in the next answer even when its file event is late (I1080).** macOS delivers every file event late and a busy machine can too, so a lookup sent right after a save could answer from the old text unless it named the file. Every call now also compares the write time of the solution's source files with the one it last read, and reads the ones that moved; nothing is written into your tree. Above 2 000 source files only those already edited or saved in the session are compared, and a new file still waits for its event. With `--no-watch` nothing changes. Covered by `SyncAsync_ForASaveWhoseEventHasNotArrived_ReadsItWithoutAPathHintAndOnlyOnce`, `Documents_ListsEveryFileUpToTheLimitAndNonePastIt`, `Documents_ListsALinkedFileOnceAndNoGeneratedFile`, `Moved_IsTrueOnlyWhenTheWriteTimeOfAFileThatExistedChanged`, `Changed_WhileAnotherCallRecordsAndForgetsFiles_NeverReadsAHalfCopiedSet` and `TheFirstExternalSaveOfAProcess_IsInTheAnswerOfALookupSentRightAfterIt`.
- Tests: a full local run no longer fails because another process briefly holds a file (I1074, I1075). Restoring a shared fixture file used to be tried once and could leave the file modified; it is now retried for about ten seconds and still fails if the file never frees. Deleting a temp folder that is still held no longer fails the test, and copying a fixture skips a folder deleted during the copy. The `workspace_status` size tests no longer count the restore, first-compilation and slow-call lines, and print the whole answer when they fail. The test for deleting a folder tree works in a temporary copy, so it can no longer leave `terse-recursive-probe/Probe.cs` in the repository. Covered by `RestoreAsync_WhileAnotherHandleHoldsTheFile_RetriesAndPutsBackTheTextAndItsTimestamp`, `WorkspaceStatus_OnAFixtureCopyNeverRestored_AddsOneRestoreLineTheLineCountLeavesOut` and `WriteText_WithDeleteAndRecursive_RemovesTheWholeTree_AndRefusesOneHoldingADocumentThisWorkspaceCompiles`.

## [0.90.2] - 2026-12-25

### Fixed

- **0.90.1 was tagged but never published: its release run stopped at the test step on one E2E that checks the `timing` line of `changed_files` (I1077).** The run's log cuts the failing value off, so the cause is the most likely one, reproduced locally: over a clean tree the tool answers from one `git status` probe and skips the other git reads, but it measured the gap between two timestamps even for a skipped read, so a busy machine could print `numstat=1` where the line promises `0`. Under load 6 of 200 clean listings showed a nonzero skipped phase, now 0 of 600. Each phase now reports the time of its own git read, and a read that did not run reports exactly `0`. `ChangedFiles_OnACleanRoot_AnswersZeroFilesFromTheProbeAlone_AndADirtyRootStillListsEveryKind` checks the same pattern and now prints the whole answer when it fails; `Timed_ForPhasesThatNeverRanGit_ReportsZeroForEachOfThemAndTheProbesOwnTime` and `Timed_ForPhasesThatRanGit_ReportsEachReadsOwnTimeAndTheQueueOfAllOfThem` pin the arithmetic. This release carries everything listed under 0.90.1.

## [0.90.1] - 2026-12-25

### Fixed
- **A dropped call to another project's `async` method is an error only where a build reports it (I1073).** Outside an async method the compiler raises `CS4014` only when it can see that the called method is async. The workspace links projects by source and sees it; a build references the compiled assembly and does not. In a solution that lists `CS4014` in `WarningsAsErrors`, every edit, `get_diagnostics`, `analyze` and `gate` therefore counted errors a clean build did not have: 21 on one 6 000-file project, now 0. Calls the build does report stay reported: inside an async method, in top-level statements, and to a method of the same project. The `usings=` of a multi-file edit no longer lands in a file that does not need it because of such a call. Known limits (I1076): the same call inside an `unsafe` block, in an async method or in top-level statements, is still reported, although a build reports it only at `LangVersion` `preview`; and in code that declares its own `GetAwaiter` extension for `IAsyncEnumerable<T>`, a dropped call returning one is not reported although a build reports it. Covered by `CompilerAsync_ForADroppedCall_ReportsWhatABuildAgainstTheCompiledLibraryReports`, `CompilerAsync_ForADroppedCallInTopLevelStatements_ReportsWhatTheBuildReports`, `CompilerAsync_WhenAnAnalyzerSuppressesAnotherWarning_StillReportsWhatTheBuildReports`, `ADroppedCallToAnAsyncMethodOfAnotherProject_IsNotAnErrorBecauseTheBuildHasNone` and `AddMember_WhoseCallDropsAnotherProjectsTask_LandsTheUsingOnlyInTheFileThatNeedsIt`.

## [0.90.0] - 2026-12-25

### Added

- **`read_text select=` prints one node of a JSON file (I1033).** `select="$.paths['/bonds'].get"` answers `lines 120-184` and the node's raw text, so the lines can be passed on and the text reused as an `edit_text` anchor. A path is `$` followed by `.name`, `['name']` or `[0]` steps, and the leading `$` may be left out. Wildcards, filters, slices, unions, negative indexes and `..` are refused by name. Comments, trailing commas and a UTF-8 byte order mark are accepted. A missing path names the deepest prefix that resolved and what it holds: its keys, closest first and at most 20, or its element count. It works with `paths=`, `ref=` and archive entries, and is refused beside a line range or a markdown view. When a key repeats in one object, the first one is printed. Covered by `Rendered_ForAPathThatResolves_PrintsTheRawNodeUnderItsLineRange`, `Rendered_ForAConstructOutsideTheGrammar_RefusesItByName`, `Rendered_ForAMissingPath_NamesTheDeepestResolvedPrefixAndWhatItHolds` and `ReadText_WithSelect_PrintsOneNodeOfALargeJsonForAFractionOfTheWholeRead`.

- **Four policy rules for delegate-shaped values, each `warn` by default: `TERSE118 delegateReturn`, `TERSE119 constantLambda`, `TERSE120 lambdaLocal` and `TERSE121 localFunctions`.** `delegateReturn` flags a method that returns a lambda or anonymous method as a delegate, also through `?:`, `??`, `??=`, a cast or a `switch` expression; `Expression<...>`, `Delegate` and `object` returns are left alone. Both `delegateReturn` and `lambdaLocal` ask the compiler for the declared type (I1028), so an alias of `Expression<...>` is left alone and a delegate created over a lambda (`new EventHandler((s, e) => ...)`) counts as the lambda, while `new Timer(() => ...)` does not. In a file no project compiles only the framework's own delegate names are provable, so a custom delegate type and a delegate creation are not flagged there. `constantLambda` flags a lambda declared with an empty parameter list whose whole body is a literal, a `const` field or an enum member, so `_ => true` is left alone - a constant declared in another file or assembly is resolved by the compiler, except in a file no project compiles, where only a constant of the enclosing type is provable. `lambdaLocal` flags a local that only ever holds a lambda and is only subscribed, passed on (`handler!` and `[handler]` included), assigned or returned; one that is also invoked, or that may hold a caller's delegate (`given ?? (() => ...)`), is not flagged. `localFunctions` flags every local function. Neither of those two fires in a top-level program, where no type could hold the method. A lambda passed straight to a call is never `delegateReturn` or `lambdaLocal`. As with every rule only what an edit introduces counts, each is `reject`, `warn` or `off`, and `overrides` scopes it: `{"paths":["UnitTests/"],"rules":{"constantLambda":false}}` keeps `Returns(() => 5)` legal in tests. Because a declared `policy` section enables every rule it does not name and a top-level `"action"` applies to all of them, **a project whose `.terse.json` sets `"policy":{"action":"reject"}` now rejects these four shapes too**; set the key to `false` to keep the old behaviour. Covered by `AddMember_WithADelegateShapeTheProjectRejects_IsRolledBackNamingTheRuleAndTheFix`, `ReplaceSymbol_WithABodyThatDeclaresALocalFunction_IsRolledBackNamingTerse121`, `AddMember_WithLambdasPassedStraightToACallAndAMethodGroupReturned_LandsWithNoPolicyLine`, `WriteText_WithAConstantLambda_LandsUnderTheFolderThatTurnsTheRuleOffAndIsRejectedElsewhere`, `Inspect_ForAMethodReturningALambdaAsADelegate_ReportsDelegateReturn`, `Inspect_WithASemanticModel_JudgesAReturnedLambdaByTheTypeTheMethodDeclares`, `Inspect_WithASemanticModel_JudgesALambdaLocalByTheTypeItHolds`, `NeedsModel_IsTrueOnlyWhereAFindingHangsOnAType`, `Inspect_WithASemanticModel_ResolvesAConstantDeclaredInAnotherFileAndLeavesAReadonlyFieldAlone`, `Inspect_ForALambdaLocalThatIsOnlySubscribedOrPassedOn_ReportsLambdaLocalOnce`, `Inspect_ForLocalFunctions_ReportsEachOneByName` and `Introduced_ForAMemberThatAlreadyHeldALocalFunction_ChargesOnlyTheSecondOne`.
- **`terse update` says what an update needs and changes nothing**: the installed and the latest version, every other running server by pid, start time, version and directory, and the command to run. On Windows a running server locks the tool's files, so it says to disconnect those sessions first. `workspace_status` adds `NOTE terse X is installed; this server is Y - reconnect with /mcp to use it` when the tool store holds a newer version than the server that answers. Covered by `Update_NamesTheRunningServerItsDirectoryAndTheCommandAndChangesNothing`, `Update_WhileServersHoldTheFilesOnWindows_NamesEachOneAndWhatToDoFirst`, `Update_WhenNothingLocksTheFiles_NamesTheCommand`, `Update_WhenTheInstalledVersionIsTheLatest_SaysSo` and `InstalledVersion_ComparesTheToolStoreWithTheRunningServer`.
- **`search_text` and `search_regex` take `scope=src` or `scope=test`**, as `search_symbols` and `find_usages` already did. Only files under a project of that half are searched. It is refused beside `root=` or an absolute glob outside the workspace, which have no projects. Covered by `Search_WithScope_KeepsOnlyTheFilesOfThatHalfsProjects` and `AScopeThatIsNoHalfOfTheSolutionOrRidesBesideRoot_IsRefusedNamingWhatToPass`.
- **`get_symbol_source path=` and `get_file_outline` read a `.cs` file outside every workspace**, whether or not a workspace is loaded, from the file's own syntax. The answer is tagged `outside-workspace  <path> - HEURISTIC, read from the file's own syntax`. Covered by `GetSymbolSource_ForAFileOutsideEveryWorkspace_ReadsTheMemberFromItsSyntax`, `GetFileOutline_ForAFileOutsideEveryWorkspace_ListsItsMembers` and `GetSymbolSource_ForAnOutsideFileThatIsNotOnDisk_IsStillRefusedWithARemedy`.
- **Response format: a call the server spent more than 10 s on ends with `timing callMs=N writeQueueMs=N`** (`TERSE_CALL_TIMING_MS`), so a slow call can be told apart from a slow hook or an open permission prompt. An answer that already carries `elapsedMs=`, or a `retryWith=` token, does not get the line. Covered by `ACallPastTheTimingThreshold_EndsWithTheServersOwnTimeAndTheWriteQueueWait`.
- **`xaml_add_element position=before` and `position=after` land the markup beside the target, as its sibling (I1041).** There was only `first` and `last` inside a parent, so placing a link between two siblings meant removing one and adding it back. Covered by `XamlAddElement_AtEveryPlacement_IndentsLikeItsSiblingsAndKeepsEachTagOnItsOwnLine`.
- **`terse call batch` runs up to 25 tool calls after one workspace load (I1056).** `--json` takes an array of `{"tool": ..., "arguments": {...}}`, inline, from `@<file>` or from standard input. The calls run in order in one process, so a later one sees what an earlier one wrote. Each answer follows a `call 1/3 read_text` line, a refused call does not stop the rest, and the exit code is 1 when any was refused or its tool answered `ERROR`. Every answered call writes its own `timing` line to stderr; only the first carries the load. A single `terse call` prints what it did before, except that unreadable `--json` is refused before the workspace loads. The guard's note for a session with no server names the command. In a session whose client never connected, 1 187 single calls spent 2.43 h loading the workspace again. Covered by `Call_Batch_LoadsTheWorkspaceOnceAndAnswersEveryCallUnderItsOwnHeading`, `Call_Batch_RunsItsCallsInOrderSoALaterOneReadsWhatAnEarlierOneWrote`, `Call_Batch_ExitsWithOneWhenACallWasRefusedOrItsToolAnsweredAnError`, `Call_BatchThatCannotBeRead_IsRefusedBeforeLoadingAnything`, `Parsed_ForCallsOfSeveralTools_KeepsTheOrderTheToolsAndTheirArguments`, `Parsed_ForABatchItCannotRun_NamesTheCallAndWhatIsWrong` and `Parsed_ForMoreCallsThanTheLimit_RefusesTheWholeBatch`.
- **An `edit_text edits=` entry with only `path` and `newText` creates that file (I1058)**, inside the same compile gate as the other entries, so a new file and the edit that uses it land or roll back as one change. The path must not exist and must be inside the workspace; an entry that carries an `oldText` for a missing file is still refused with `DocumentNotFound`. A rollback leaves no new file behind, and `undo_last_change` reverts the edited files but keeps the created one, as after a `write_text` batch. The remedy for a name nothing declares now names this entry. Covered by `EditText_ABatchCreatingAFileAndEditingAnotherToUseIt_LandsBothUnderOneCompileGate`, `EditText_ADryRunOfABatchCreatingAFile_WritesNothingAndItsTokenLandsBoth`, `EditText_ABatchCreatingAFileThatIsRolledBack_LeavesNoNewFileAndEveryOldByte`, `EditText_AnEntryCreatingAFileThatIsNotSource_WritesIt`, `EditText_AnEntryThatMayNotCreateItsFile_IsRefusedAndWritesNothing` and `EditText_ABatchCreatingAFileWithUsings_LandsEachUsingOnlyInTheFileThatNeedsIt`.

### Changed
- **Response format: `search_text`, `search_regex` and `find_files` no longer end with a `paths=[...]` line, and `get_type_outline` and `get_symbol_source` of a type no longer end with `symbolIds=[...]` (I1063).** Every entry already stood in the listing above it. `changed_files` and `get_file_outline` keep theirs. Covered by `SearchTextAndSearchRegex_OverSeveralFiles_PrintOnlyTheRecordsAndNoPathsLine`, `FindFiles_OverSeveralFiles_NamesEachFileOnceAndPrintsNoPathsLine`, `GetTypeOutline_AndGetSymbolSourceOfAType_PrintNoSymbolIdsLine` and `ChangedFiles_OverTwoFiles_StillEndsWithAPathsArgument`.
- **Response format: `diff_text` and a `get_symbol_source symbolIds=` batch stop at 47 104 characters (I1061)**, the ceiling `read_text` already has, because a client saves a longer answer to a file; the first member of a batch is always returned whole. `diff_text` ends at a whole line and names the `skipLines=` that continues it; the batch ends with `PARTIAL N of M symbolIds answered before the 47104-character ceiling` and a `next:` call naming the rest. Covered by `DiffText_PastTheInlineCeiling_StopsAtALineAndSkipLinesReadsEveryLineOnce` and `GetSymbolSource_WithABatchPastTheInlineCeiling_EndsWithPartialAndNamesTheIdsNotReached`.
- **Response format: each entry of a `get_type_outline symbolIds=` batch starts with `type T:<id>` instead of `1 types` (I1021)**, so two types of one name can be told apart; the answer for a bare name several types share drops its `1 types` lines too. Covered by `GetTypeOutline_ForTwoTypesOfOneName_HeadsEachWithItsIdAndPrintsNoCountOfOne`.
- **`TERSE115 duplicatedLiterals` stays quiet in projects that reference a test framework (I1062).** 490 of 550 such warnings in one week named a test file, and 4% of the literals became a constant. A top-level `rules` entry or `"action"` now governs production projects only; an `overrides` entry that names the rule (`{"paths":["tests/"],"rules":{"duplicatedLiterals":true}}`) turns it back on for tests, unless a home file sets `allowOverride:false`. **A project that set the rule to `reject` stops rejecting it in tests until it adds that entry.** Edits, `write_text stage=true`, `analyze` and `gate` agree; a file no project compiles is judged as before. Covered by `DuplicatedLiterals_InATestProject_AreReportedOnlyWhereAnOverrideNamesTheRule` and `Judged_ForARepeatedLiteral_KeepsItOutsideTestsAndWhereAnOverrideNamesTheRule`.
- **The batching reminder of `terse guard --post-batch` now reaches 90% of sessions instead of half (I1064).** Three weekly readings had the same sign: the next message carried two or more calls more often in reminded sessions by 11.6, 15.9 and 24.9 points. The remaining 10%, chosen by the first SHA-256 byte of the session id, still gets no reminder, and both groups are still logged. The change applies to the read, plural and `Bash` reminders alike. Covered by `IsHeldOut_IsAFirstSha256ByteOfTheSessionIdBelow26` and `IsHeldOut_HoldsOutAboutATenthOfTheSessions`.

- **Seven tool schemas are about 720 tokens shorter (I1031).** `search_regex`, `search_text`, `get_symbol_source`, `get_symbol`, `get_type_outline`, `get_file_outline` and `workspace_status` no longer repeat in the tool description what a parameter's own description already says. No tool, parameter or default changed. Covered by `AFactAParameterStates_IsNotRepeatedInTheToolsOwnDescription` and `EveryPinnedHeadroom_NamesAnAdvertisedTool_AndHoldsOnTheRunningSurface`.
- **While no server is connected, the guard lets built-in tools through and says to reconnect with `/mcp`.** Each server records itself in `~/.terse/live/<pid>.json` on its first request and removes the record when it stops; a record whose process is gone does not count, one that cannot be read keeps the guard on, and a server that announces itself also records the older servers already running. With only another directory's server connected the guard still denies, and names the reconnect. Before any server of this version has run there is no record folder, and the guard denies as before. A long sleep is denied either way, on its own or beside a replaced command. Covered by `TheGuard_DeniesWhileTheServerIsConnectedAndLetsBuiltInsThroughOnceItIsGone`, `Judged_WhenEveryRecordedServerIsGone_LetsTheCallThroughAndSaysHowToReconnect`, `Judged_WhenOnlyAnotherDirectorysServerIsConnected_StillDeniesAndNamesTheReconnect`, `Judged_WhenNoServerEverRecordedItself_KeepsDenying` and `Judged_ForALongSleepWhileNoServerIsConnected_StillDeniesIt`.
- **The guard allows pauses that add up to two seconds or less**, in `Bash` and `PowerShell`. A longer `Start-Sleep` after `Stop-Process` names `Wait-Process` with the same ids. Covered by `Bash_ForAPauseOfTwoSecondsOrLess_AllowsIt`, `Bash_ForAPauseThatAddsUpToMoreThanTwoSecondsOrCannotBeRead_DeniesIt`, `PowerShell_ForAPauseOfTwoSecondsOrLess_AllowsIt` and `PowerShell_ForALongPauseAfterStopProcess_NamesWaitProcessWithTheSameIds`.
- **Response format: guard refusals are shorter.** None carries usage statistics any more, a long command is abridged instead of echoed whole, a pipeline is listed as one command, a `cd` stays with the command that depends on it, and a `PowerShell` refusal no longer says `Bash`. Covered by `Reason_ForAnyDenial_CarriesNoUsageStatistics`, `Routing_ForAPipelineNothingReplaces_ListsItWholeNotStageByStage`, `Routing_ForACompoundInAnotherDotNetTree_CarriesItsRootAndKeepsThePipelineAndTheCdTogether`, `PowerShell_ForAMixedBatch_NamesTheSearchCallAndTheStatementsToRunUnchanged` and `PowerShell_ForASingleReplacedStatement_NeverCallsItBash`.
- **Response format: a failed test's message is cut to its head and tail.** A line keeps 1 200 characters at the start and 400 at the end, a message about 4 000 and an answer about 24 000; every failed test is still named. When anything was cut, the answer adds a line `full text of every failure: <file>`; those files are removed after two days. One field answer was 234 693 characters and the client refused it. Covered by `RunTests_ForAFailureThatPrintsAWholeRecord_CutsItAndNamesTheFileHoldingTheFullText`, `RenderTest_ForFailuresThatPrintWholeRecords_StaysWithinAFewKilobytesPerFailure` and `RenderTest_ForTwentyHugeFailures_BoundsTheWholeAnswerAndStillNamesEveryTest`.
- **The `PostToolBatch` nudge needs two single independent read-only calls in a row, and backs off.** It used to follow nearly every single read. A call that uses what the previous one answered never counts, and within a session it speaks on the 1st, 2nd, 4th, 8th, ... such pair. Covered by `RunAsync_ForASecondReadNamingWhatTheFirstAnswered_InjectsNoNudge`, `RunAsync_ForALongRunOfSingleIndependentReads_BacksOffInsteadOfNudgingEveryOne` and `GuardPostBatch_AfterTwoSingleTerseReadsInARow_NudgesOnlyTheNudgeArmSessionAndLogsBoth`.
- **Response format: `terse doctor` prints `guard=project` or `guard=managed`** when the hook is in the project's or the managed Claude Code settings. The project search now climbs from the solution to the repository root. Covered by `ProjectGuard_ForASolutionBelowTheRepositoryRoot_FindsTheGuardAtThatRootAndNamesItsSource` and `ProjectGuard_NeverLooksAboveTheRepositoryRoot`.
- **Response format: `gate` runs `resx_validate` and `xaml_validate` over the `.resx`, `.resw` and XAML files in its scope (I1042)** and answers `clean  validated=24 (resx_validate 23, xaml_validate 1) remaining=0`, or `FAILED` with the findings, instead of `skipped ... no project compiles as C#`. A glob naming only such files works, so 23 culture files are one entry. In a folder or a changed-file scope that also holds C#, the changed resource and XAML files are checked too. Findings on keys and lines the change did not touch are counted as `preExisting=N`; a file that does not parse, or a new culture file with missing keys, fails. So does a XAML reference on an untouched line whose key another XAML file declared at the ref and no longer does, because the key or the whole file was deleted (I1055). A scope holding only such files does not wait for a reload. Covered by `Gate_ForAnUntouchedReferenceWhoseKeyAnotherFileLost_FailsAndKeepsAnOldBrokenOnePreExisting`, `Sources_NameEveryChangedFileAsTheRefHeldIt_AndSkipANewOne`, `Parse_ForTextThatStartsWithAByteOrderMark_ReadsItsKeys`, `Gate_OverResourceAndXamlGlobs_RunsTheirValidatorsAndAnswersTheirVerdict`, `Gate_ForMarkupItCannotReadOrThatIsNewOrSitsBesideCSharp_NeverAnswersClean`, `Gate_OverResourceFilesAlone_AnswersTheirValidatorsVerdictInsteadOfSkippingThem` and `Gate_OverElevenPathsOfWhichEightAreResourceFiles_GatesTheThreeSourceFilesAndValidatesTheRest`.
- **Response format: a nested `CLAUDE.md` over 6 000 characters arrives as a digest (I1048)**: every heading, every section whose heading names rules, and every paragraph, item or table that states a rule (`must`, `never`, `avoid`, `only`, ...), kept whole, with the `read_text` call for the full text. It used to be injected whole, and a write below rules past 10 000 characters was refused and had to be sent again. A file whose digest would keep most of it still arrives whole. Covered by `PostToolUse_ForALongRuleFile_InjectsADigestHoldingEveryRuleAndNoBackground`, `PostToolUse_ForALongRuleFile_KeepsEveryShapeARuleIsWrittenIn`, `PreToolUse_ForAWriteAfterTheDigestOfALongRuleFile_IsNeitherDeniedNorConverted` and `PreToolUse_ForAPreviewableWriteBelowALongUnseenRuleFile_IsPreviewedWithTheDigestInsteadOfRefused`.
- **Response format: `errors in scope:` names each file's most frequent error id, and says `PHANTOM` for errors the last green `build` compiled the code without (I1043).** The label needs a green `build` of that project in this server and only compile-gated edits since: a change from outside, a reload, an undo or an `allowErrors=true` edit removes it. The loaded model can miss code a build target generates, so an edit reported 17 errors on every write while the build was clean. Covered by `AnEditBesideErrorsTheGreenBuildDoesNotHave_LabelsThemPhantomAndNamesTheirId`, `Describe_ForErrorsTheGreenBuildDidNotHave_SaysHowManyArePhantomAndTheRepeatKeepsTheLabel` and `Describe_ErrorsInSeveralFiles_RanksTheFilesByCountAndFoldsTheRest`.
- **Response format: one space after the closed tag in seven more record shapes (I1019)**, as `search_symbols`, `find_usages` and `xaml_*` already write it: `EXACT`, `HEURISTIC`, `TYPED` and `BINARY` in `resx_find`, `resx_get` and `resx_usages` (and `src`/`test` there), the `NOT rewritten` list of `rename_symbol`, unused `x:Key`/`x:Name` records, `package_list outdated=true` and the hits `find_usages` reports from projects that are not loaded. The two spaces that end a path, key, kind or package id stay. Covered by `ResxGet_ShowsAMissingTranslationInsteadOfOmittingTheKey`, `ResxFind_ByValue_FindsTheTranslatedText`, `ResxUsages_SeparatesTheRoslynResolvedUsageFromTheTextualOnes` and `Verdict_NamesTheCurrentAndTheNewestVersion_TaggedHeuristic`.
- **`run_tests noBuild=true` refuses a binary older than its sources (I1046).** It ran the old binary and warned below the verdict. `force=true` still runs it with that warning. When the last build wrote that assembly somewhere else, the answer names the path. Covered by `RunTests_WithNoBuildAfterASourceChangedSinceTheBuild_IsRefusedNamingTheFileAndForceRunsItWithAWarning`.
- **`search_text` and `search_regex` search files up to 2 GB (I1047).** A file over 16 MB was skipped; it is now read in 8 MB pieces with correct line numbers. A match or `context=` lines spanning two pieces can be missed. UTF-16 files over 16 MB are still skipped and named. Covered by `SearchText_OverALogPastSixteenMegabytes_FindsEveryLineWithItsNumber`, `SearchText_OverAFileOfOneHugeLine_ReportsThatLineOnce` and `SearchText_OverAWideTextFileTooLargeToScan_NamesTheFileItSkipped`.
- **Response format: `compilations=realized` says `shared with N concurrent call(s)` when parallel calls waited on the same compilation.** Four parallel calls each reported about 125 s and read as four compilations. Covered by `Shared_CountsEveryCallThatOverlapped_AndSaysNothingForALoneOne`.
- **`resx_usages` compiles only the projects that declare the key's accessor, not the whole solution (I1040).** Covered by `ResxUsages_OnAColdLoad_CompilesOnlyTheProjectsThatCanNameTheKey`.
- **`find_implementations` compiles only the projects whose base lists can lead to the type (I1053).** Base lists and `using` aliases are read from syntax first and followed from type to type across projects; a project with a source generator that can add types is still compiled and its generated types are followed too. A type from a referenced assembly, or a solution with a dependent project that is not C#, is searched whole as before. `explore_symbol` counts implementations the same way. On one 150-project solution a single interface compiled 111 projects in 90 s. Covered by `FindImplementations_OnAColdLoad_CompilesOnlyTheProjectsWhoseBaseListsNameTheType`, `FindImplementations_OnAColdLoad_StillFindsATypeAnotherProjectDerivesThroughAnAlias`, `ProjectsAsync_ForEveryWayABaseCanBeNamed_KeepsTheDerivingProjectAndTheFullAnswer`, `ProjectsAsync_ThroughAnIntermediateInterfaceOfAnotherProject_FollowsTheChain`, `ProjectsAsync_WhenAGeneratorDeclaresTheIntermediateType_FindsTheHandWrittenTypeBelowIt` and `ProjectsAsync_ForAMetadataTypeOrAMemberNothingCanOverride_LeavesTheSearchWhole`.
- **Response format: `search_symbols` counts in `generators=not run in N projects` only projects whose generators can really add a declaration, and reads each file's declared names once (I1027).** The .NET SDK gives every project analyzers, so nearly every skipped project was counted, and all of them were searched when nothing matched. The names are kept until the file changes, so ten `queries=` cost one pass. Covered by `FactsAsync_ForTenConcurrentQueries_WalksADocumentOnceUntilItsTextChanges`, `From_ForAFrameworkGeneratorsAttributeOrAnAliasOfIt_SaysTheProjectGenerates`, `Generates_ForSdkProjectsWithoutATriggerAttribute_IsFalseAndTheirGeneratorsReallyEmitNothing` and `SearchSymbols_ForAnExactNameOnAColdLoad_SearchesOnlyTheProjectThatDeclaresIt`.
- **`search_symbols query=` no longer compiles every project to look for Razor components (I1025).** Projects without a `.razor` or `.cshtml` file are skipped, also when a rename or an added member looks up the Razor file of a type. The single-query search ran the source generators of the whole solution after finding its match. The 0.89.0 notes blamed a background warm; no warm follows a load. Covered by `SearchSymbols_ForAnExactNameOnAColdLoad_SearchesOnlyTheProjectThatDeclaresIt`.
- **Response format: an `allowErrors=true` edit includes its diagnosis in the `timing` line, and stops at the edited project when that project is already broken (I1059).** The line was written before the new errors were counted, so a slow forced edit never showed why. When the edited project has new errors, its dependents are compiled in the background and the answer adds `N dependent project(s) not compiled - get_diagnostics lists their errors`; `errors=+N` then counts the edited project only. When the edit leaves no errors, the state before it is no longer compiled for comparison. Covered by `EditText_LandedWithAllowErrors_TimesItsDiagnosisAndStopsBeforeTheDependentsOnceTheEditedProjectIsBroken`, `IntroducedAsync_WhenTheEditedProjectIsBrokenItself_NamesItsErrorsAndLeavesTheDependentsUncompiled`, `IntroducedAsync_WhenOnlyADependentBreaks_CompilesItAndNamesTheCaller`, `IntroducedAsync_ForABodyEditThatCompiles_ChecksOneProjectAndNeverDiagnosesTheBaseline` and `Including_ADiagnosisRunAfterTheApply_AddsItsTimeAndNamesItsScope`.

### Fixed
- **A stopped test run no longer leaves its test program running (I1029).** When a test hung, `dotnet test` or the deadline ended the test host first, so the xUnit v3 test executable it had started lost its parent, was missed by the tree kill, and kept the project's binaries locked. The server now records the processes a run starts, once a second, and stops the ones still alive when the run hits its deadline, is cancelled, or is ended by the hang detector. Only a process seen under that run, with the same start time, is stopped; one hosted by `dotnet`, `MSBuild` or `VBCSCompiler` is left alone, because another build may be using it. Windows and Linux only: macOS keeps the previous tree kill. Covered by `RunAsync_WhenTheMiddleOfTheTreeExitsBeforeTheDeadline_StopsTheProcessItLeftBehind`, `Stop_WhenTheProcessIdNowBelongsToALaterProcess_LeavesThatProcessRunning`, `RunTests_WhenATestNeverFinishes_NamesThatTestInsteadOfAnsweringNothing` and `RunTests_WhenTheDeadlineExpiresBeforeAnyResult_KeepsWhatTheRunHadAlreadyPrinted`.
- **On Linux and WSL the guard still knows a server is running after the clock jumps forward (I1037).** The start time .NET reports there follows the wall clock, so a jump of over a minute made a live server's record look like a reused pid, and the record was deleted. The record now also holds the start ticks from `/proc/<pid>/stat`, which no clock change moves; a record without them is judged by time as before. Covered by `SameProcess_ComparesStartTicksWhereBothAreKnownAndTheClockOnlyOtherwise`, `Parse_ForAProcStatLine_ReadsTheStartTicksPastAnyProcessName` and `Live_ForAServerWhoseClockMovedAnHourSinceItStarted_KeepsItWhereStartTicksExist`.
- **Response format: `rename_symbol renameFile=true`, `move_type_to_file` and `extract_interface` say what reached disk when MSBuild's build host drops the call (I1038).** The answer carries `landed=` and `not landed=` and one next step: a retry is safe, delete the old file to finish the move, or do not retry. A rename whose file move was dropped now reports the rename as applied and names `move_type_to_file`, because the old name no longer resolves. If the old file was already gone and the new one not yet written, the new one is written. Covered by `GuardedAsync_AMoveDroppedBeforeAnyFileChanged_SaysNothingLandedAndThatARetryIsSafe`, `GuardedAsync_AMoveDroppedAfterTheNewFileLanded_NamesTheOldFileToDeleteInsteadOfARetry`, `GuardedAsync_AMoveDroppedBetweenDeletingTheOldFileAndWritingTheNewOne_WritesTheNewOneSoTheTypeIsNotLost`, `GuardedAsync_ARenameWhoseFileMoveWasDropped_NamesMoveTypeToFileBecauseTheOldNameNoLongerResolves` and `GuardedAsync_ADryRunOrAnotherFailure_IsRethrownUntouched`.
- **`replace_symbol add=` accepts members of one partial type spread over several files without `addTo=` (I1035).** It compared the declarations, not the type, and refused `SplitHandler, SplitHandler` as two different types. The helper lands in the part that holds the first target. Covered by `ReplaceSymbol_AddForMembersOfOnePartialTypeInTwoFiles_LandsTheHelperOnceWithoutAddTo` and `ReplaceSymbol_AddForMembersOfTwoDifferentTypes_IsStillRefusedNamingBoth`.
- **`find_files root=` with a glob that opens with a folder reads only that folder, and finds it behind a folder link (I1022).** `logs/*.txt` used to walk the whole root first, and a junction or symlink named in the glob answered `0 files`. A glob with no folder, such as `*.sln`, still walks everything and still skips links. Covered by `FindFiles_WithRootAndAGlobOpeningWithAFolder_ListsThatFolderEvenThroughALink` and `From_ForAGlob_NamesTheFolderAndDepthItCanReach`.
- **Creating a `.cs` file no longer reloads the whole solution (I1039).** MSBuild rewrites the project file while the file is added and terse puts its bytes back, but the watcher still counted that as a project change, so the next call reloaded every project and compiled them again - about two minutes on 150 projects, often seen as a call queued behind `run_tests`. A project file whose content is the one that was loaded is now ignored; an outside edit still reloads, and so does a new file another project or target framework could also compile. Covered by `WriteText_CreatingASourceFile_NeverReloadsTheSolution_AndALaterProjectEditStillDoes`, `WriteText_CreatingAFileAnotherProjectAlsoGlobs_StillReloadsSoThatProjectSeesIt`, `IsComplete_OnlyWhenNoOtherProjectCouldCompileTheAddedFile` and `BeginRewrite_ForAProjectFileEditedSinceTheLoad_RefusesSoTheEditStillReloads`.
- **The hooks read their input as UTF-8 on Windows (I1052).** They used the console code page, so when the folder-rules hook echoed a tool answer, Cyrillic text came back as `╨₧╤é╨┐`. The same hook hands a write back as a dry run, so non-ASCII **content** of a `write_text` could reach the file already corrupted. `terse call --json -` had the same defect. Covered by `GuardFolderRules_EchoingAToolResultWithCyrillicText_KeepsItWhateverTheConsoleCodePageIs` and `GuardFolderRules_ConvertingAWriteWithCyrillicContent_NeverRewritesThatContent`.
- **The XAML editors find the right closing tag when a child of the same type is self-closing, and read past a `>` inside an attribute value.** `<Grid x:Name="A"><Grid/></Grid>` was refused, or the markup landed one level out. Covered by `XamlAddElement_AroundASelfClosingChildOfTheSameType_FindsTheRightClosingTag`.
- **The XAML editors keep the file's layout (I1041).** `xaml_remove_element` takes the whole line instead of leaving a blank one; `xaml_add_element` indents like the siblings, keeps the closing tag on its own line and uses the file's line endings; `xaml_set_property` puts a new attribute on its own aligned line where the tag has one per line. Covered by `XamlRemoveElement_ForAnElementOnItsOwnLine_TakesTheWholeLineWithIt`, `XamlAddElement_First_LandsAboveTheFirstChildOnItsOwnLines`, `XamlAddElement_IntoAnElementWrittenOnOneLine_OpensItWithTheClosingTagOnItsOwnLine`, `XamlAddElement_ForMarkupCopiedAtTheFilesDepth_DoesNotIndentItTwice` and `XamlSetProperty_InATagWithOneAttributePerLine_AddsTheNewOneOnItsOwnAlignedLine`.
- **`gate` and `analyze baseRef=` count a naming finding as pre-existing when the name is unchanged (I1044).** Adding an interface to the base list of a long-existing `...Manager` type failed the gate with `TERSE106`, because the list shares the name's line. Covered by `Gate_ForANameTheChangeOnlySharesALineWith_CountsItPreExistingAndStillReportsANewOne`.
- **`resx_rename` renames the generated designer's accessor and its lookup key too (I1045)**, instead of asking for a regeneration. Covered by `ResxRename_OfAKeyTheDesignerExposes_RenamesItsAccessorAndLookupToo`.
- **`build project=<name>` finds the project when a folder without a project file has the same name (I1049).** It passed the folder to MSBuild, which answered `MSB1003`. Covered by `ResolveProject_WithANameAFolderWithoutAProjectFileShares_ReturnsTheProjectNotTheFolder`.
- **A generic type resolves by its metadata name, ``IFactory`2`` or ``Some.Namespace.IFactory`2`` (I1050).** It answered `AmbiguousSymbol`. A fully-qualified type name whose short name is too common is also tried as a documentation id. Covered by `FindImplementations_ByAGenericMetadataName_ResolvesTheArityItNames`.
- **The `N calls in a row` hint is given only when one call could have carried both (I1051)**: not for searches over different files, nor when `staged=`, `baseRef=`, `root=` or `ref=` differ. Covered by `Steer_ForTwoCallsOneBatchCannotCarry_SaysNothing` and `Steer_ForTwoSearchesOfTheSameFiles_StillNamesTheQueriesBatch`.

- **Creating a `.cs` file no longer leaves `<Compile Include>` items in an SDK-style project (`NETSDK1022`).** Two causes: a project holding an empty `<ItemGroup>` was not recognised as unchanged, and a project file another process held open could not be replaced while the edit still reported success. When a concurrent edit also landed, only the added items are taken out. If the file still cannot be put back, the answer says so and names only the items to delete. Covered by `WriteText_CreatingFilesInAProjectWithAnEmptyItemGroup_AddsNoCompileItemAndStillBuilds`, `OnlyRedundantCompileItems_WhenTheItemLandedInAnEmptyItemGroup_IsAttributable`, `RestoreAsync_WhileAnotherProcessHoldsTheProjectFileOpen_StillPutsTheOriginalBytesBack` and `RestoreAsync_WhenAConcurrentEditAlsoLanded_KeepsTheEditAndDropsOnlyTheRedundantItem`.
- **The guard no longer reads a commit message as commands (I1017).** The body of a quoted heredoc that `git` reads is ignored when the opener line goes on (`git commit -F - <<'EOF' && git push`) and when the message holds quotes or `<<`; the rest of that line is still judged. Covered by `Guard_ForAMessageHeredocGitReads_NeverJudgesItsBodyAsCommands` and `Guard_ForAReadBesideAHeredocOrInOneTheShellRuns_StillDeniesItWhole`.
- **A leading `cd` is followed when a group, subshell, substitution or `${NAME}` comes after it (I1018, I1057).** `cd <dir> && { cat a.txt; tail -3 b.log; }` and `cd <dir>; ls a; F=$(git grep -l x)` were judged in the starting directory. A `cd` inside such a construct, one in the background and one into a missing directory are still not followed. Covered by `Guard_ForALeadingCdOutOfTheTreeBeforeAGroupOrASubstitution_JudgesTheRestThere`, `Guard_ForACdInsideAConstructOrOneThatMayNotMoveTheShell_KeepsJudgingInTheTree` and `Routing_ForAReadInAGroupAfterACdIntoTheTree_NamesTheFileFromTheWorkspace`.
- **A trailing read piped into a filter that writes a file is never stripped from a chain (I1026).** `git add a && git diff --cached | sort -o snap.txt` ran without the write. `sort -o`, `iconv -o`, `uniq IN OUT`, `dos2unix FILE`, and a `sed` script that is more than addresses, `p`, `d`, `q`, `=` and plain `s///` now deny the chain whole. Covered by `Guard_ForAnAndChainEndingInAGitReadThatWritesAFile_IsNeverRewrittenAsATrailingRead` and `Guard_ForAnAndChainWhoseReplacedLinksAreOnlyATrailingRead_RunsTheChainWithoutThem`.
- **The guard denies a recursive `grep` or `rg` over a bare folder or over the working directory (I1036)**: `grep -rn x src` and `grep -rn x`, as it already did for `src/`. A folder the search tools skip, a missing one, and a search redirected to a file still run. Covered by `Guard_ForARecursiveSearchOfABareFolderOrOfTheWorkingDirectory_DeniesItNamingTheSearch` and `Guard_ForASearchThatNamesNoServedFolder_StillAllowsIt`.
- **A built-in `Write` or `Edit` is allowed in a folder that does not exist yet when no .NET project sits at or above it (I1065)**, so scratch files under the temp folder need no retry; a refused `Write` of a new file now names `write_text ... force=true`. Covered by `Guard_ForAWriteIntoAFolderNotCreatedYetOutsideEveryDotNetTree_AllowsIt`, `Guard_ForAWriteIntoAFolderNotCreatedYetInsideADotNetTree_StillDeniesItAndNamesWriteText` and `Guard_ForAWriteBesideAScratchProject_DeniesItAndNamesTheWriteThatWorksThere`.
- **The guard judges a path where the command puts it.** A leading `cd` into another repository, and a `PowerShell` variable assigned a literal in the same command, are followed; a replaced command named only inside a quoted string is not a command. Covered by `Guard_ForATextReadAfterACdToATypeScriptRepository_AllowsIt`, `PowerShell_ForAVariableAssignedALiteralOutsideTheTree_AllowsTheReadThatUsesIt`, `PowerShell_ForAVariableThatMayLandInTheTree_StillDeniesTheRead` and `Guard_ForAReplacedCommandNamedOnlyInsideAStringWithEscapedQuotes_RunsTheCommandAsTyped`.
- **A guard remedy carries the search pattern as `query=`, only paths as `glob=` or `path=`, and `root=` when the command addressed another .NET tree.** Covered by `Routing_ForAShellTextRead_CarriesThePatternAsTheQueryAndOnlyPathsAsTheGlob` and `Routing_AfterACdIntoADotNetTree_AddressesTheFileFromTheWorkspace`.
- **A search that selected no file because its glob names a skipped folder says so.** It adds `EXCLUDED  '<glob>' matches <file> on disk` and the `root=` call that searches it, and `root=` on a `.claude` folder now searches the files directly inside it. Covered by `ASearchWhoseGlobOnlyMatchesSkippedFiles_SaysExcludedAndNamesTheCallThatReadsThem`, `TheCallAnExcludedSearchNames_FindsTheText` and `AZeroSearchThatSkippedNothing_SaysNothingAboutExclusion`.
- **An `edit_text edits=` batch that renames a method and rewrites its call site lands (I1023).** An anchor that matched several times was refused even when another entry of the batch rewrote every match but one. It is now tried once more after the other entries; one that is still ambiguous is refused with the matches that are left. Covered by `EditText_ARenameWhoseOtherMatchAnotherEntryRewrites_LandsInEitherOrder` and `EditText_AnAnchorStillAmbiguousOnceTheOtherEntriesLanded_IsRefusedWithTheSitesThatAreLeft`.
- **Response format: an `edit_text edits=` dry run in which nothing lands prints no `retryWith=` token (I1020).** It said `applies this preview` for a preview that changes nothing. Covered by `EditText_ADryRunInWhichNothingLands_HoldsNoToken` and `EditText_ADryRunLandingInThreeSourceFiles_HoldsAPreviewToken`.
- **An `edit_text` anchor that differs from the file only by trailing whitespace at a line end is told so (I1024)**, with the line number on both sides. The answer blamed the indentation. Covered by `EditText_AnAnchorThatDiffersOnlyByATrailingSpace_NamesThatLineInsteadOfAnIndentation`, `Remedy_ForAnAnchorThatDiffersOnlyInTrailingWhitespace_NamesTheLineOnBothSides` and `Remedy_ForAnyOtherMismatch_SaysNothing`.


## [0.89.0] - 2026-12-18

### Changed

- **Response format: `find_usages` no longer ends with a `paths=[...]` line, and `read_text` of a whole `.cs` file - outline or verbatim - no longer ends with `symbolIds=[...]` (I1011).** A one-week scan of 217 sessions saw two or more of their entries reach the next two calls in 6.5% of `find_usages` answers and 0.8% of `read_text` ones, about 75 500 tokens a week; the outline already names every member. `get_file_outline`, `changed_files`, `find_files`, `search_text` and `search_regex` keep their line. Covered by `FindUsages_AcrossFiles_EndsWithNoPathsArgument`, `FindUsages_OnTheWidestSymbol_StaysUnderItsBudget`, `ReadText_OfAWholeNarrowCSharpFile_EndsWithNoSymbolIdsLineInEitherForm` and `GetFileOutline_OfANarrowFile_EndsWithAPasteReadySymbolIdsArgument`.
- **Response format: an outline names an instance constructor by name, `Type.#ctor`, or `Type.#ctor(Order, int)` when the type has several.** Under the default `ids=short` it used to print the full documentation id, about 330 characters for a six-argument constructor, while the name path already resolved the short form. Static constructors keep their documentation id. The nearest-name suggestions of a `SymbolNotFound` use the same short form. Covered by `GetSymbolSource_OnAMemberTheTypeDoesNotDeclare_OffersItsConstructorAmongTheNearest`, `Abbreviated_ForAnOverloadedConstructor_NamesTheTypeAndItsShortParameterTypesThatParseBackToTheSameConstructor`, `Abbreviated_ForTheOnlyConstructor_IsTheTypeAndTheConstructorMarkerAlone`, `RoundTrips_ForAStaticConstructor_IsFalseSoItKeepsItsDocumentationId`, `GetFileOutline_KeepsTheDocumentationIdForAMemberAShortNameCannotAddress` and `GetFileOutline_OfANarrowFile_EndsWithAPasteReadySymbolIdsArgument`.
- **`contains=` on `get_file_outline` and `get_type_outline` takes `|` as alternation.** `contains="Width|Dpi|#ctor"` keeps every member any term names; it used to match the `|` literally and answer `0 of N members`. Covered by `Matches_TreatsEveryBarAsAnAlternativeAndIgnoresCaseAndBlankTerms` and `GetFileOutline_WithContainsCarryingAlternatives_KeepsEveryMemberAnyAlternativeNames`.
- **The `/mine-sessions` scan stopped reading a project-mix shift as a guard leak (I1016).** `bash breakdown` places a shell text call by its literal leading `cd` target, else by the session folder, and prints `.NET tree`, `other tree` and `dir gone` apart; `BATCH` counts a run of line-ranged reads of one file as a missed `read_text ranges=` and knows `edit_text rows=`; STEERING TEXT prints one row per tool and `paths=`/`symbolIds=` lift line, followed when two or more of its entries reach the next two calls; a second scan ending on the same day replaces that window's history line, so `TREND` never compares a run with itself.
- **`TERSE114` charges a lower code health score only when the edit introduced a smell.** A 20-line edit to a file that already carried Low Cohesion was rolled back for it. Now a drop with no new smell lands, and a rejected one names only the new smell: `code health 8.8 - this edit introduced Complex Conditional GdiHost.OnSizeChanged; 1 smell(s) were already there`. A file newly below the threshold is still charged whole. Covered by `Introduced_ForAScoreThatDroppedWithNoNewSmell_ChargesNothingBecauseEverySmellWasAlreadyThere` and `Introduced_ForAScoreThatDroppedWithANewSmell_ChargesItNamingOnlyTheNewSmell`.
- **Response format: the `WARNING guard=absent` line names where it looked, and is decided again on every `workspace_status` and `load_workspace`.** It was decided once at startup, so hooks restored by hand still read `guard=absent` beside a `guard=current` doctor line. A `terse guard` hook in the project's `.claude/settings.json` or `.claude/settings.local.json` now counts, and the doctor's `assets:` line uses the same detection. The warning also rides once on the first answer of any other tool in a session, never on an answer carrying a `retryWith=` token, which must stay the last line; `TERSE_FIRST_NOTICE=0` turns that off. Covered by `Notice_WhenTheGuardIsAbsent_NamesWhereItLookedAndTheInstallCommand`, `FirstAnswerNotice_WhenTheGuardIsAbsent_RidesOnTheFirstAnswerOfAnyToolOnce`, `FirstAnswerNotice_OnAStatusTool_LeavesItToThatToolsOwnLine`, `FirstAnswerNotice_WhenEveryAssetIsInstalled_AddsNothing`, `ProjectGuard_WhenTheProjectSettingsRunTerseGuard_CountsTheGuardAsInstalled` and `ProjectGuard_WhenNoProjectSettingsRunIt_KeepsTheGuardAbsent`, `CarriesToken_ForAnAnswerEndingInARetryToken_KeepsTheNoticeOffIt` and `TheFirstNonStatusAnswer_CarriesTheAbsentGuardWarningOnce`.
- **Response format: `workspace_status verbose=true` labels each MSBuild message from a loaded project `MSBUILD advisory`** under a `N MSBuild message(s) from project(s) that loaded - advisories, not load failures:` line, because Roslyn's `Msbuild failed when processing the file` wording read as a failure. Covered by `WorkspaceStatus_Verbose_ListsTheAdvisoryWarningWithoutCallingItAFailure`.
- **A guard denial of a compound command leaves out the weekly telemetry sentence**, which was repeated on every such denial; a single-command denial keeps it. Covered by `Inspect_ForACompoundCommand_LeavesTheWeeklyTelemetryOutOfTheDenial`.
- **`ls -l`, `ls -la`, `ls --full-time` and `ls --time-style=…` route to `find_files … stamps=true`**, not to the outline of a `.cs` operand, which has no timestamp. A plain `ls` of a source file still routes to its outline. Covered by `Inspect_ForALongListing_RoutesToFindFilesWithStampsNotToAnOutline` and `Inspect_ForAPlainListingOfASourceFile_StillRoutesToItsOutline`.
- **`find_files`' `EXCLUDED` answer for a concrete path names the `find_files root="<its folder>" glob="<its name>" stamps=true` call** that lists its time and size. Covered by `FindFiles_ForAConcretePath_TellsAbsentApartFromExcluded`.
- **The `PostToolBatch` shell nudge fires only on two read-only `Bash` calls where the second does not use what the first printed.** It used to fire on dependent calls too. A command that writes, builds or runs anything ends the run, as do `env` and `printenv`, whose output is never stored, and a token of six or more characters that the first answer printed and the first command did not contain marks the second call as dependent. Covered by `RunAsync_ForASecondBashCallNamingWhatTheFirstPrinted_InjectsNoShellNudge`, `RunAsync_ForASecondBashCallThatIsNotReadOnly_InjectsNoShellNudge` and `RunAsync_ForTwoIndependentReadOnlyBashCallsWithAnswers_StillInjectsTheShellNudge`.
- **`get_file_outline` answers from syntax when the compilation is still realizing after 10 s**, tagged `HEURISTIC parsed from syntax`, and the compilation keeps warming for the next call. On a cold 156-project solution an outline waited 38 s for 27 referenced projects to compile. `ids=full` still waits, because it promises documentation ids. `xaml_outline` no longer goes through the semantic sync at all. Covered by `FileAsync_WhenTheCompilationOutlastsTheWait_AnswersTheSyntaxOutlineTaggedHeuristic` and `FileAsync_WhenTheCompilationIsReady_AnswersTheSemanticOutlineWithNoSyntaxNote`.
- **`find_usages` lists HEURISTIC text matches in the sibling solution's projects that are not loaded**, up to ten, below its `NOTE incomplete` line; the scan reads at most 3 000 files, skips any over 512 KB, and says so when it stops. The only consumer of an interface lived in `App.Mac.slnx` and the answer read as "no consumer". Covered by `ASubsetSolution_IsNamedByStatusUsagesAndAMissingDocument`.
- **A truncated `search_text` whose every match is in one file names `read_text path="<file>" tail=N`** instead of leaving only the `narrow with glob=` steer, which cannot narrow a single file. Covered by `SearchText_TruncatedInsideOneFile_NamesTheTailReadInsteadOfANarrowerGlob`.
- **The compile gate emits the project only when an edited `await`/`yield` member holds a by-ref value (I1002).** The I984 emit ran for every edit touching a member that contains `await` or `yield`. It now runs only when that member holds a ref-like value (an `allows ref struct` type parameter and a `foreach` whose enumerator is ref-like included), a `ref` local or `ref`/`in` argument, a by-reference return, or a `lock` - the shapes whose `CS4007`, `CS9217` or `CS8178` only emit reports; every other await-member edit skips both emits. Covered by `Carries_ForAnAwaitMemberHoldingOnlyPlainValues_IsFalseSoTheEmitIsSkipped`, `Carries_ForAMemberWithAByRefValueTheEmitCanReject_IsTrue`, `AddMember_HoldingARefLocalAcrossAnAwait_IsRolledBackThoughNoRefStructIsInvolved` and `AddMember_AwaitingInsideARefReturningCallsExpression_IsRolledBackThoughNoRefStructIsInvolved`.
- **Response format: an edit whose in-scope error files and counts match the previous edit answer's in the same workspace answers `errors in scope: unchanged (N)` (I1012).** N is the sum of the per-file counts, the same as the `(N in scope)` counter. An edit into a project that already fails re-listed the same files on every write; 268 of 563 such lines in a week (48%, 18 949 tokens) were byte-identical to the previous answer's. A different set, an answer with no line in between (a rollback, or no errors in scope) and `verbose=true` list the files in full; the comparison is made only when the line is rendered, so a policy-refused edit or the doctor's own probe never stands in for a list the agent saw. Covered by `Recalled_ForTheSameSitesTwice_AnswersUnchangedWithTheirCount`, `Recalled_WithVerbose_ListsTheSitesEvenWhenUnchanged`, `Recalled_ForADifferentErrorSet_ListsItAgain`, `Recalled_AfterAnAnswerThatPrintedNoSitesOrAForget_ListsThemAgain`, `Recalled_InAnotherWorkspaceOrWithNoRoot_ListsTheSitesThoughTheyMatch`, `TwoEditsBesideTheSamePreExistingErrors_ListTheFilesOnceThenAnswerUnchanged`, `AnEditAfterARolledBackOne_ListsTheFilesAgain`, `AnEditAfterAVerboseRolledBackOne_ListsTheFilesAgain` and `AVerboseEditBesideTheSameErrors_StillListsTheFiles`.
- **Response format: `changed_files`, `search_text` and `search_regex` write one space, not two, after a closed-vocabulary column (I997)** - after `+N -N` and the status letter, and after the `qN` tag: `a.md  +1 -0 M`, `b.md  +1 -0 ?`, `notes/**  +? -? ? x8 untracked`, `src\A.cs:4  q1,q2 text`. The run after a path and after a `containers=` declaration is unchanged, so `paths=`, `unique=` and the folded-row count still cut on it. Covered by `ChangedFilesAndSearchText_WriteOneSpaceAfterAClosedTag_AndKeepEveryParserWorking` and `Paths_ForRecordsWithOneSpaceAfterTheirClosedTag_KeepsEveryPathWhole`.
- **Response format: the `find_usages impact=true` file rows, `find_registrations`, `list_endpoints`, the `xaml_*` records and the Razor records write one space, not two, after `EXACT`/`HEURISTIC` and after the `src`/`test` marker (I1003)**, matching I992: `A.cs  EXACT src 1 usage(s)`, `V.xaml:11  EXACT SubmitButton  Button  Window/Grid/Button[0]`, `C.cs:12  HEURISTIC AddSingleton  in C.M  text`. The run after a path, a kind, a key or a method is unchanged. Covered by `XamlRegistrationAndImpactRecords_WriteOneSpaceAfterAClosedTag`.
- **Response format: a `replace_symbol_body` or `edit_text` dry run that would be rolled back holds its edit under a bare `retryWith=rN` (I1001)**, as `replace_symbol` and `add_member` already did (I874). The note above it now reads `would be rolled back as issued - land the declarations the errors name first, then replay the token alone, which is compile-gated again`, instead of claiming that the replay always rolls back. The rollback is read from the gate's own `WARNING this edit introduces` line, never from the diff, so a preview whose text quotes the phrase keeps its landing token. Covered by `ReplaceSymbolBody_ADryRunThatWouldBeRolledBack_HoldsItSoTheReplayLandsOnceTheCalleeDoes`, `EditText_ADryRunThatWouldBeRolledBack_HoldsItSoTheReplayLandsOnceTheCalleeDoes` and `EditText_ADryRunWhoseNewTextQuotesTheRollbackPhrase_StillHoldsALandingToken`.
- **Response format: an `edit_text` or `write_text` that leaves the shipped `SKILL.md` over its budget names where to cut (I1006).** After the `budget=27200 used=N over=N cut=N chars added=N` trailer it adds one line, `cut candidates: L9-9 ~100 tok, L11-11 ~52 tok, L13-13 ~12 tok` - the three longest paragraphs, list items or table rows of the section the edit touched, as line ranges `read_text ranges=` takes, with their token cost. Under the budget nothing is added. Covered by `Trailer_OverTheBudget_NamesTheThreeLongestBlocksOfTheTouchedSectionAsCutCandidates`, `Trailer_UnderTheBudget_NamesNoCutCandidates`, `Trailer_OverTheBudget_NamesTheTokensTheEditAdded` and `EditText_OnTheShippedSkillOverItsBudget_NamesTheLongestBlocksOfTheTouchedSectionAsCutCandidates`.
- **Response format: four steering lines nobody acted on are dropped or moved (I1013).** A `build`, `run_tests`, `list_tests` or `clean` repeat answers `repeat #N of this exact call ...` only when nothing was written and no watcher event landed since; the `N document(s) changed since` and `the file watcher reported N change(s)` variants are gone, because that repeat is a correct re-run. `NOTE re-ran: stamp moved <what> a->b` is gone from `build`, `run_tests` and `changed_files` for the same reason; `NOTE re-ran: no stamp` stays. `next: rerun_failed` now ends only a red run while failures of an earlier run of the same target and scope are still unpassed, not every first red run. `load_workspace` explains `compilations=cold - the first semantic call realizes them ...` once per process and prints the bare `compilations=cold` after that. An unscoped `changed_files` no longer offers `next: diff_symbols - maps each hunk ...`; a listing scoped by `path=`, `paths=` or `baseRef=` still ends with its exact call. Covered by `Record_WhenDocumentsWereWrittenBetweenTheTwoCalls_AnswersNothingBecauseTheRepeatIsACorrectReRun`, `Record_ForAnUnwrittenRepeatAfterAWrittenOne_StillCountsEveryCall`, `Remember_AfterAListingUnderADifferentStamp_AnswersNothingBecauseTheReRunIsCorrect`, `RunTests_RepeatedAfterAnExternalEditTheWatcherHasNotDrained_RunsAgainInsteadOfReplayingStale`, `RerunSteered_ForARedRunThatFollowsARedRunOfTheSameScope_EndsWithTheBareRerunFailedCall`, `FollowsRed_IsTrueOnlyWhileARedRunOfTheSameTargetIsRemembered`, `RunTests_RedTwiceForTheSameScope_EndsTheSecondAnswerWithRerunFailed` and `EveryStandingOffer_IsPrintedOncePerToolPerProcess_AndEveryTruncationSteerOnEveryCall`.
- **`search_symbols` searches only the projects that can hold a match (I1004).** On a cold workspace every uncompiled C# project is first checked against the names its own syntax declares: every ASCII letter and digit of the pattern's name part must appear in one declared name, which every substring, CamelHump, spaced and dotted match passes, and only a project holding such a name is compiled. A skipped project with analyzer references still runs its source generators when no hand-written declaration matches anywhere; when one does, the answer gains `generators=not run in N projects declaring no match by hand`. On fixtures/SelectionSolution an exact-name search searches 1 of 3 projects; the background warm that follows a load still realizes the rest, so the gain is the search's own wait, not the warm's. Name resolution for edits is unchanged. Covered by `SearchSymbols_ForAnExactNameOnAColdLoad_SearchesOnlyTheProjectThatDeclaresIt`, `SearchSymbols_ByCamelHumpSpacedAndDottedPatternsOnAColdLoad_ListsWhatTheFullSearchListed` and `Declares_ANameThePatternMatcherAccepts_AdmitsTheFile`.
- **Response format: `load_workspace` on a directory holding a solution beside one named for another system loads the one this host can build (I1014)** - `App.sln` over `App.Mac.slnx` on Windows, the preference auto-discovery already applied - and adds a `host=windows picked=App.sln skipped=App.Mac.slnx` line. Two solutions neither named for a system are still refused with `holding 2 candidates`, and a solution beside its own `.slnf` still counts as one. Covered by `SolutionIn_ASolutionBesideItsOwnMacTwin_AnswersTheOneTheHostCanBuild`, `HostPick_ASolutionBesideOneNamedForAnotherSystem_PicksTheOneTheHostCanBuild`, `HostPick_TwoSolutionsNamedForNoSystem_PicksNeither`, `HostSkippedLine_ForADirectoryTheHostRuleResolved_NamesThePickAndBothSkipped` and `LoadWorkspace_WithADirectoryHoldingASolutionAndItsMacTwin_LoadsTheHostsAndNamesTheSkipped`.
- **Response format: `get_type_outline` on a bare name two or three types declare outlines each one under a `type T:<id>` line (I1014)** instead of answering `AmbiguousSymbol`, the way a member read already answers up to five overloads. A name a member shares, or more than three types declare, still refuses. Covered by `GetTypeOutline_ForABareNameTwoNamespacesDeclare_OutlinesEachTypeUnderItsOwnIdInsteadOfRefusing`, `GetTypeOutline_ForANameOnlyMembersShare_StillRefuses` and `GetTypeOutline_ForAnAmbiguousTypeName_CostsLessThanTheRefusalPlusTheBatchItReplaced`.

### Fixed

- **The folder-rules hook no longer injects `CLAUDE.md` files for paths a tool only mentioned.** A `workspace_status` whose MSBuild messages named `Common\Common.Domain\Common.Domain.csproj` appended about 33 KB of unrelated rules, and a ranged `read_text` of a skill file injected the rules of every folder the file's text named. A response path now counts only for the listing tools, as a pointer, or as a line-opening `path:line` record of a call that addressed no path, which is how `get_symbol_source symbolId=` names the file it read. Covered by `PostToolUse_ForAPathAStatusAnswerOnlyQuotes_InjectsNothing` and `PostToolUse_ForAReadOfAFileWhoseTextNamesAnotherFolder_InjectsNothingForThatFolder`.
- **`edit_text usings=` skips a namespace the project already imports globally and lands the rest in order inside the using block.** It used to prepend every entry above the file's own directives, and the next `gate` reported `CS8019` for each. Covered by `EditText_WithAGloballyImportedUsingBesideOneTheFileNeeds_LandsOnlyTheNeededOne`.
- **A call that arrives while `build` or `run_tests` has unloaded the workspace to release MSBuild file locks says so**, naming the solution and steering away from `load_workspace`, which would race the run. It answered `no workspace is loaded` with that very remedy. The `undo_last_change` history is now carried across that unload and reload. Covered by `Resolve_WhileABuildHasTheWorkspaceUnloaded_SaysSoAndSteersAwayFromLoadWorkspace` and `Undo_AfterTheServersOwnUnloadAndReloadForALockedBuild_StillRevertsTheEdit`; once the run ends without reloading, the plain `load_workspace` remedy returns (`Resolve_AfterARunSettledWithoutReloading_SteersBackToLoadWorkspace`).
- **The guard no longer judges the lines of a quoted, terminated heredoc body as commands (I1009).** A `git commit -q -F - <<'EOF'` whose message had a line starting `ls -l src/...` or `cat CHANGELOG.md` was denied whole and routed to `find_files`. A sealed body fed to `git` is now opaque text; a heredoc fed to anything else - a shell, or `cat >` into a script that runs later - is still judged line by line. Covered by `Guard_ForACommandLineInsideASealedHeredocBody_JudgesItAsTextNotAsACommand`, `Guard_ForAHeredocBodyFedToAShell_StillJudgesEveryLineAsACommand` and `Guard_ForARealReadAfterASealedHeredoc_DeniesOnlyThatRead`.
- **An `&&` chain whose trailing read is piped into a stdin filter now runs without it (I999).** `git add … && git commit -m … && git show --stat HEAD | tail -20` was denied whole. The trailing link is now stripped when its first stage is a replaced read and every later stage is a stdin filter with no redirect: `head`, `tail`, `grep`, `wc`, `cat` or `nl` reading stdin only, or `sed`, `sort`, `uniq`, `cut` or `tr` (an option that writes a file, such as `sort -o`, is not yet recognised - I1026). The answer names `history`. A `tee`, a `>` or any other consumer still denies the chain whole. Covered by `Guard_ForAnAndChainWhoseReplacedLinksAreOnlyATrailingRead_RunsTheChainWithoutThem`, `Guard_ForAnAndChainEndingInAGitReadThatWritesAFile_IsNeverRewrittenAsATrailingRead` and `Render_ForAnAndChainWithAPipedTrailingRead_EmitsTheChainWithoutItAndNamesHistory`.
- **A literal `cd` is now followed through `|| exit`, `--`, `-P`/`-L` and a redirect on the `cd` itself (I1010).** `cd <dir> || exit 1; tail -5 log.txt`, `cd <dir> 2>/dev/null && cat a.txt`, `cd -- <dir> && cat a.txt` and four other shapes were judged in the session's .NET directory and denied, although `<dir>` exists outside every .NET tree. A `cd` whose fallback does not end the shell (`|| true`, `|| cd src`), and a `cd` into a directory that does not exist, are still judged where the shell started. Covered by `Guard_ForAReadAfterACdThatEitherLandsOutOfTheTreeOrEndsTheShell_JudgesItInThatDirectory` and `Guard_ForACdWhoseFailureDoesNotEndTheShell_KeepsJudgingTheWorkingDirectory`.
- **`search_regex queries=[...]` no longer repeats a line an expression reaches across blank lines (I1000).** `^\s*def ` printed every Python `def` three times, once per blank line before it, and counted it three times. A line is now reported and counted once, as the description already promised. Covered by `SearchRegex_WithSeveralQueriesAndAnExpressionSpanningBlankLines_ReportsEachLineOnce`.
- **`edit_text retryWith=` skips a held edit that already landed (I998).** An entry whose `newText` contains its own `oldText`, in a file that already holds that `newText`, is not applied a second time. The answer names it `NOTE held edit N skipped`, and a token whose every edit landed answers `0 files changed - every held edit already landed`; an entry whose `oldText` still occurs outside its `newText` is replayed as before. Covered also by `Landed_OnlyWhenEveryOldTextLeftSitsInsideTheNewText`. Covered by `EditText_ReplayingAPreviewTokenWhoseEditAlreadyLanded_SkipsItAndNamesItInsteadOfApplyingItTwice` and `EditText_ReplayingABatchTokenWithOneEditAlreadyLanded_AppliesOnlyTheOther`.

## [0.88.0] - 2026-12-11
### Added

- **`policy.overrides` scopes rules to part of the tree.** Each entry takes `paths` (globs relative to the workspace root: `UnitTests/` is everything under it, `/*.Tests/**` is anchored at the root, a glob without `/` matches the file name anywhere) and `rules`, merged like a `rules` entry. One entry applies to a file: the most specific match, the later one on a tie. It changes only the rules it names, so a test folder can take `codeHealth` at `warn` while production code keeps `reject`. The nearest `.terse.json` that declares `overrides` replaces the list, so a linked worktree's copy is not stacked on its main checkout's. A `.terse.json` below the repository root is still not read; the README now says so instead of "cascades like `.editorconfig`". `"allowOverride": false` in the home `.terse.json` stops every other file from declaring `overrides`, even one that sets `allowOverride` back to `true`; they are named back as ignored. `analyze`'s history-based `TERSE114` lines follow the override too, and `analyze ids=` no longer answers `NOT_ENABLED` for a rule only an override turns on. Covered by `MayEnforce_ForARuleOffEverywhereButAnOverride_IsTrueAndAnalyzeCountsItAsEnabled`, `For_APathAnOverrideMatches_ChangesOnlyTheRulesTheOverrideNames`, `For_TwoMatchingOverrides_TakesTheMostSpecificWhicheverWasDeclaredFirst`, `Match_ForEachPathSpelling_AnswersWhetherTheFileIsCovered`, `LoadAsync_ForFilesBelowAHomeThatClosedTheEscapeHatch_IgnoresTheirOverridesEvenWhenOneReopensIt`, `LoadAsync_ForAWorktreeCopyOfARepoFileThatClosesTheHatchItself_KeepsOneSetOfOverridesAndNamesNothing`, `Findings_UnderOverridesThatTurnCodeHealthOffAndDownPerFolder_ScopesEachFilesLines`, `WriteText_ForAWorkspaceDocumentAnOverrideRelaxes_LandsWithAWarningAndAnalyzeTagsTheOverride` and `WriteText_OutsideEveryOverridePath_IsStillRejectedByTheRuleAsConfigured`.
- **Response format: a policy finding an override changed ends `override=<glob>`, and one it removed is named in a `NOTE policy override <glob> relaxed ... - rejected without it` line** on the edit and its `dryRun`; `analyze` carries the `override=` tag. Covered by `Relaxed_ForAFindingTheOverrideRemoved_LabelsItAndTheVerdictPrintsANote` and `WriteText_DryRunUnderTheMostSpecificOverride_NamesItAsHavingTurnedTheRuleOff`.
- **`load_workspace name=` binds a short handle for the loaded solution (I990).** Later calls pass `workspace=<name>` and resolve to it before any other match, case-insensitively, and the load answer ends `workspace=<name>`. A name another loaded solution already holds is refused with `ERROR InvalidArgument` naming that solution, and nothing is loaded. `unload_workspace` forgets the name; the unload `build` and `run_tests` do to release file locks keeps it. Covered by `Alias_BoundAfterTheLoad_ResolvesCaseInsensitivelyRefusesARivalRootAndIsForgottenOnUnload`, `Alias_AcrossALockReleasingUnloadAndReload_StillResolves` and `LoadWorkspace_WithAName_PrintsItResolvesLaterCallsByItAndRefusesItToARivalSolution`.
- **`workspace_status` names the projects with no `obj/project.assets.json`, read from disk on every call (I973).** It prints the same `restore=missing in N project(s): ...` line `load_workspace` prints, and once a project the load named has its assets both answer `restore=done since load in N project(s): ... load_workspace reload=true picks them up`, because the workspace keeps answering without those packages until it is reloaded. Covered by `WorkspaceStatus_OnAProjectNeverRestored_NamesItAndOnceItsAssetsAppearSaysToReload`.
- **`terse call --json @<file>` and `--json -` read the tool arguments from a file or from standard input (I974).** A 25-edit batch on the command line overran the 32 767-character Windows limit. A missing file answers `ERROR InvalidArgument: --json @<path>: file not found` with exit code 1 before any workspace loads. The command line no longer expands System.CommandLine response files, which had tokenized `@file` before `--json` saw it. Covered by `ResolveAsync_ForALiteralObject_AnswersItUnchangedWithoutReadingStandardInput`, `ResolveAsync_ForNoArguments_AnswersNullWithoutReadingStandardInput`, `ResolveAsync_ForADash_ReadsTheObjectFromStandardInput`, `ResolveAsync_ForAnAtPath_ReadsTheObjectFromThatFile_PastTheWindowsCommandLineLimit`, `ResolveAsync_ForAnAtPathThatDoesNotExist_AnswersInvalidArgumentNamingTheFile`, `ResolveAsync_ForABareAt_AnswersThatItNamesNoFile`, `Call_WithTheArgumentsInAFile_AnswersExactlyAsTheInlineObjectDoes` and `Call_WithTheArgumentsInAFileThatDoesNotExist_RefusesItBeforeLoadingAnything`.
- **The `PostToolBatch` hook also catches two single `Bash` calls in a row (I993).** `terse guard --post-batch` keeps a single `Bash` call in the session's run record, and when the next message is again one `Bash` call it injects one sentence: send independent shell commands in ONE message as parallel `Bash` calls, or chain them with `;`. It fires once per run, never after a terse call, and follows the I931 hold-out. Covered by `RunAsync_ForASecondSingleBashCallInARow_InjectsTheShellNudgeOnceAndLogsItsArm`, `RunAsync_ForTwoSingleBashCallsInAHeldOutSession_InjectsNothingButLogsItHeld`, `RunAsync_ForABashCallAfterATerseRead_InjectsNoShellNudge` and `RunAsync_WhenABashCallSitsBetweenTwoSingleReads_ForgetsTheReadRun`.
- **`edit_text section=` takes a parent path, `section="## [Unreleased] > ### Fixed"` (I975).** The child is looked up only inside its parent, so the same subsection under an older version is never hit. With `place=append` or `place=prepend` an absent child is created at the end of the parent with a blank line above and below its heading; without `place=` it is refused naming the parent and the headings it holds. An appended `newText` that opens with a heading now gets a blank line above it. Covered by `Resolve_ForAPathWhoseChildTitleRepeatsInAnotherVersion_AnswersTheOneInsideTheParent`, `Resolve_ForAnAbsentChildThatMayBeCreated_AnswersTheParentAndTheHeadingToCreate`, `Resolve_ForAnAbsentChildThatMayNotBeCreated_NamesTheParentAndTheHeadingsItHolds`, `Resolve_ForAChildNoDeeperThanItsParent_IsRefusedEvenWhenItMayBeCreated`, `Resolve_ForAHeadingWhoseTitleCarriesAnAngleBracket_IsLookedUpWhole`, `EditText_WithASectionPathWhoseChildIsAbsent_CreatesItAtTheEndOfTheParentAndAppendsIntoItOnceItExists`, `EditText_WithASectionPathWhoseChildIsAbsentAndNoPlace_IsRefusedByNameAndWritesNothing` and `EditText_AppendingANewTextThatOpensWithAHeading_KeepsOneBlankLineAboveIt`.

### Fixed

- **An unknown key in the `policy` section, or inside a rule object, is named back instead of silently ignored.** An `overrides` block written before the feature existed had no effect and said nothing, and neither did `{"codeHealth":{"acton":"warn"}}` or a negative `limit`. The `WARNING terse: policy ignored ...` line now also lists the policy keys that exist. Covered by `Parse_WithAnUnknownPolicyKey_NamesItAndListsTheKeysThatExist`, `Parse_WithAnUnknownKeyInsideARuleObject_NamesItAndStillAppliesWhatItRecognises`, `Parse_WithMalformedOverrideEntries_NamesEveryBadPartAndKeepsNone` and `WriteText_UnderAHomePolicyCarryingAnUnknownKey_NamesTheKeyInsteadOfDroppingIt`.
- **The guard reads a function defined with the `function` keyword as it reads `name()` (I980).** `function go { /scratch/r.sh; }`, followed by a quoted heredoc stored in that script and `go`, no longer skips the heredoc body. Covered by `Guard_ForAHeredocTheShellExpandsOrRunsOrThatLandsInTheTree_StillDeniesIt` and `Guard_ForAFunctionDefinedOnlyInsideAStoredQuotedHeredoc_StillNeverReadsItsBody`.
- **The guard no longer reads a variable's name after a backslash as a second assignment, and never routes an unassigned `$VAR` to a writer (I994).** `S=/scratch; sed -i "s/x/\\S/" "$S/t.py"` was denied with `'$S/t.py' is not assigned in this command`, because the `S` in `\\S` counted as rebinding `S`; a backslash binds a name only when it opens a word (`read \S`). A denial that does name an unassigned variable now prints no `Call this instead` call, instead of `edit_text path="$S/t.py"`. Covered by `Guard_ForAnAssignedVariableWhoseNameFollowsABackslashInsideAnArgument_StillResolvesItsLiteral`, `Guard_ForAVariableABackslashedWordRebinds_StillDeniesTheRead` and `Guard_ForASedOfAVariableThisCommandNeverAssigns_NamesNoReplacementCallCarryingTheVariable`.
- **A disposed object inside a tool answers `ERROR Internal`, not `ERROR InvalidArgument` with "check the arguments" (I991).** The disposed `SemaphoreSlim` it hid came from the tool-surface check, which read the loaded workspaces without leasing them, so a parallel reload or eviction could dispose one mid-read; it now leases them. `IOException`s keep their argument answer. Covered by `Boundary_AnObjectDisposedException_AnswersInternalRatherThanAnArgumentError`, `Boundary_AnObjectDisposedExceptionInsideAnAggregate_AnswersInternalRatherThanAnArgumentError` and `ReloadAsync_WhileLeaseAllHoldsTheOldWorkspace_LeavesItsIndexesUsable`.
- **The compile gate catches a ref struct held across an `await` or `yield` (I984).** `CS4007` is reported only when the compiler lowers async and iterator methods at emit, so an edit keeping a `ReadOnlySpan<T>` alive across an `await` landed `errors=0` and the next `build` failed. When an edit touches a member containing `await` or `yield`, the gate also emits that project into a discarded stream and folds every emit-only error inside an edited member into the delta, so the edit is rolled back and its `dryRun` names `CS4007`. Covered by `AddMember_HoldingASpanAcrossAnAwait_IsRolledBackForTheErrorOnlyTheBuildReports`, `AddMember_UsingASpanOnlyAfterItsAwait_StillLandsWithNoNewError` and `EditedSpans_ForAnInsertionAfterAnEarlierDeletion_AnswersEachRangeInTheNewTextsCoordinates`. An emit error the member already carried before the edit is not blamed on it: when a candidate appears, the pre-edit project is emitted too and its errors are subtracted, and a diagnostic `GetDiagnostics` already reports - one a suppressor silences - is never counted. Covered by `ReplaceSymbolBody_InAMemberThatAlreadyHoldsASpanAcrossAnAwait_IsNotBlamedForTheErrorItFound`.
- **An indented `edit_text` anchor that a deeper copy also contains lands on the line at its own indentation (I986).** When exactly one match starts its line, that one is taken; two such lines are still refused, and `occurrence=` and `replaceAll=` count every match as before. Covered by `AtOwnIndent_ForAnIndentedAnchorADeeperCopyAlsoContains_AnswersOnlyTheLineThatStartsWithIt`, `AtOwnIndent_ForTwoLinesThatBothStartWithTheAnchor_CountsBothSoTheEditStaysRefused`, `AtOwnIndent_ForAnAnchorWithNoIndentation_LeavesTheChoiceToTheExactSearch`, `AtOwnIndent_ForACrlfFile_MapsTheLineStartBackOntoTheOriginalOffset` and `EditText_ABatchWhoseOtherEntryInsertsADeeperCopyOfTheAnchor_TakesTheLineAtTheAnchorsOwnIndent`.
- **An elided `oldText` (`...`) no longer reaches past a one-line head, swallows a `section=` entry, or stands for lines in Python or YAML (I979).** A head whose last line ends in `;` or a balanced `{ ... }` has no body; a `section=` entry inside another entry's elided span fails the elided entry; in `.py`, `.pyi`, `.yml` and `.yaml` files a line of only `...` is content, so a stale stub anchor answers `oldText matched 0 times` naming why. Covered by `Find_ForAnElidedAnchorWhoseHeadIsAOneLineMember_DoesNotReachIntoTheNextMember`, `Literal_ForEachExtension_AnswersWhetherALoneEllipsisIsContent`, `Stub_ForAStaleStubAnchorWhoseBodyWasWrittenSince_RefusesItAndForTheStubItselfAnswersNothing`, `Within_ForEachPlacement_SpansTheTextTheSectionEditRewrites`, `EditText_WithASectionEntryInsideAnotherEntrysElidedSpan_FailsTheElidedOneInsteadOfSwallowingTheSection` and `EditText_InAPythonOrYamlFile_TakesALoneEllipsisAsContentAndRefusesAStaleStubAnchor`; the overlap check resolves a `section="## A > ### B"` path the same way the edit does (`Within_ForASectionPath_SpansTheChildInsideItsParent`).
- **`edit_text retryWith=` refuses `path=` and `ifUnchangedSince=` by name instead of ignoring them (I982).** Covered by `EditText_RetryWithBesidePathOrIfUnchangedSince_IsRefusedNamingThemAndWritesNothing`.
- **`FormatServiceTests.Format_WithADirectory_TargetsEveryDocumentUnderIt` formats a private copy of the fixture, so an E2E build rewriting `obj/` can no longer empty the project it loads; `WriteText_ForABatchOfNewCSharpFilesWithoutForce_HoldsTheBatchSoTheRetryIsTheTokenPlusForce` targets paths no project compiles, so its replay never reaches the BuildHost (I976).** `WorkspaceStatus_Verbose_RanksTheToolsWhoseParameterDescriptionsCostMost` lists the tools itself instead of inheriting the listing of an earlier test.

### Changed

- **Response format: `changed_files` over a clean tree answers from one `git status` probe, git children are capped per server, and the slow-listing line names both (I989).** With no `baseRef=`, one `git status --porcelain=v2 -z` runs first and a phase it proves empty is skipped: a clean tree costs one git child instead of three. A listing with changes is byte-identical; an unborn branch or a failed probe runs every phase. At most `clamp(ProcessorCount, 2, 8)` git processes run at once per server. The line is now `timing stamp=<ms> probe=<ms> queue=<ms> numstat=<ms> name-status=<ms> ls-files=<ms>`. Covered by `Parse_ForACleanTreeWithBranchHeaders_IsConclusiveAndListsNothing`, `Parse_ForARenameRecord_SkipsItsOriginalPathEvenWhenThatPathLooksLikeAnUntrackedRecord`, `Parse_ForAnUnbornBranch_IsInconclusiveSoEveryPhaseStillRuns`, `Appended_OverTheThreshold_AddsOneLineNamingEveryPhaseInWholeMilliseconds`, `Appended_AtExactlyTheThreshold_ReturnsTheResponseUntouched` and `ChangedFiles_OnACleanRoot_AnswersZeroFilesFromTheProbeAlone_AndADirtyRootStillListsEveryKind`.
- **Response format: a red `run_tests` or `rerun_failed` prints a long failure-message line once (I977).** A message line of 60 characters or more that an earlier failure in the same answer printed is replaced by `(same as failure #k)`, or `(N lines same as failure #k)` for a run of them. A line naming `Expected`, `Actual` or `But was`, and the `at` frame line, are never folded; `verbose=true` prints every line. Covered by `RenderTest_ForFailuresRepeatingALongMessageLine_PrintsItOnceAndKeepsEachExpectedValueAndFrame`, `RenderTest_WithVerbose_PrintsEveryRepeatedLineInFull`, `Fold_ForALineAnEarlierFailurePrinted_ReplacesOnlyTheLongOneAndKeepsComparedValues` and `Fold_ForALongLineRepeatedInsideOneFailure_KeepsBothCopies`.
- **Response format: a rollback whose only new errors are names nothing in scope declares (`CS0103`) names them and the one call that lands both halves (I988)** - `replace_symbol` retry with `add=`, `replace_symbol` with `add=` for `replace_symbol_body`, the same `add_member` call, `edits=` for `edit_text`, the content or `files=` for `write_text` - on the rollback and the `dryRun` alike. Covered by `Hint_UndeclaredNamesOnly_NamesEachOnce`, `Remedy_ForANameNothingDeclares_NamesTheCallThatLandsBothForEachTool`, `Remedy_ForANameRejectedByAToolWithNoRetryToken_NamesNoRetryWith`, `ReplaceSymbolBody_CallingAHelperNothingDeclaresYet_NamesReplaceSymbolWithAdd` and `ReplaceSymbol_CallingAHelperNothingDeclaresYet_NamesAddBesideTheRetryToken`.
- **Response format: a rollback caused by the other half of a new-type-plus-member change names the two-call sequence (I985).** A `write_text`/`edit_text` that uses a member an existing type lacks also names: `add_member` it, then replay the token - or `allowErrors=true` beside the token first, then `add_member`. An edit that uses a type nothing declares (`CS0246`, no import found) names `write_text` the new file first, or `allowErrors=true` then `write_text`. Covered by `Remedy_ForAMemberOfAnExistingType_NamesTheAllowErrorsThenAddMemberSequence`, `TypeRemedy_ForATypeNothingDeclares_NamesTheCallThatLandsIt`, `TypeRemedy_BesideAnyOtherErrorOrForAToolWithNoToken_NamesNothing`, `CompileRegression_ForATypeNothingDeclaresAndNoImport_NamesTheWriteTextSequence`, `WriteText_ANewFileUsingAMemberAnExistingTypeLacks_NamesTheAllowErrorsThenAddMemberSequence` and `AddMember_UsingATypeANewFileWillDeclare_NamesTheWriteTextSequence`.
- **`write_text` creates a new `.cs` file without `force=true` where a loaded project compiles it (I996).** The create was already compile-gated; the `'...' is a C# file` refusal now answers only a path no loaded project compiles, and `files=` batches and `add_member`'s missing-file steer follow the same rule. Covered by `WriteText_ANewCsFileAProjectGlobs_IsCompileGatedWithoutForce`, `WriteText_ANewCsFileNoProjectCompiles_IsStillRefusedWithoutForce` and `WriteText_ABatchOfNewCsFilesAProjectGlobs_LandsWithoutForce`.
- **Response format: `write_text` says when it flattened a new file's CRLF content to LF (I983).** A new file whose content carries `\r\n` in a workspace whose ending is `\n` ends with `NOTE lineEndings=lf (content was <crlf|mixed>) - a new file takes the workspace's line ending` instead of converting silently. LF content in a CRLF checkout carries no note: it is what every caller sends. Covered by `WriteText_ANewFileWhoseCrlfContentIsFlattenedToLf_SaysSo_AndLfContentNeverDoes`, `Converted_CrlfContentOntoAnLfWorkspace_NamesBothEndings`, `Converted_MixedContentOntoAnLfWorkspace_SaysMixed` and `Converted_LfContentOntoACrlfWorkspace_IsNullBecauseLfIsWhatEveryCallerSends`.
- **Response format: an `edit_text` that leaves the shipped `SKILL.md` over its budget also prints `added=N` (I987)**, the tokens the edit itself added (negative for a net cut), so the author trims the addition in one pass. Covered by `Trailer_OverTheBudget_NamesTheTokensTheEditAdded` and `Trailer_ForANetCutThatStaysOver_ReportsANegativeAddition`.
- **Response format: `project_create`, `project_set_property`, `project_add_reference`, `project_remove_reference`, `package_add` and `package_remove` name the edited `.csproj` by its workspace-relative path (I981)** in the one-line answer and the diff header, instead of the absolute path. Covered by `ProjectSetProperty_WithDryRun_HeadsTheDiffWithTheWorkspaceRelativePath` and `AddPackage_WithDryRun_NamesTheProjectRelativeToTheRootRatherThanByItsAbsolutePath`.
- **Four counters of the `/mine-sessions` scan stopped overstating waste (I995).** A repeated read is a duplicate only when no write, `Bash` call or file-watcher event lies between; a tool's `tot` is the longest of its calls per message, with the old sum kept as `sum=`; the verification re-run line splits `same arguments` from `different arguments`; `AskUserQuestion` is no longer tool wall time.
- **Response format: `search_symbols`, `find_usages` and `diff_symbols` write one space, not two, after a closed-vocabulary column (I992)** - the `qN` tag, `EXACT`/`HEURISTIC` and the `src`/`test` marker: `q1 src\A.cs:4:5  EXACT T:A  class`, `A.cs  EXACT ref  src in A.M  4:5`, `a.cs:4-6  EXACT M:A.M()`, `b.md  1 hunk  HEURISTIC not a C# document in this workspace`, `B.cs  HEURISTIC co-changed  commits=2`. The run after a path, an id, a kind or an `in` container is unchanged, so the `paths=` line and the `diff_text path=` steer still cut on it, including for a path containing a space. Covered by `SearchSymbolsAndFindUsages_WriteOneSpaceAfterAClosedTag_AndKeepTheRunThatEndsAPath`, `Paths_ForUsageRecordsWhosePathContainsASpace_KeepsEveryPathWhole` and `Addressed_ForADiffSymbolsRecordWhosePathContainsASpace_AnswersThePathWhole`.

## [0.87.0] - 2026-12-05
### Changed

- **`/mine-sessions` is a skill folder now, and its scan finds more.** `.claude/commands/mine-sessions.md` (155 KB, its script re-typed by the agent on every run) became `.claude/skills/mine-sessions/`: a short entry point, one reference file per phase, and a checked-in scan with a self-test. Two new sections measure what the context carried (standing input, schemas never called, the lifetime price of every answer, text typed again, advice nobody followed) and which call sequences are worth fusing, plus quality signals a green build does not show. Token figures are billed once per message: the old ledger counted each message's `usage` once per split record, so one week read 102.8 M output tokens against a true 35.3 M. Compaction summaries no longer count as user interventions (111 against a true 48), and parallel calls no longer pay the same wait twice. A trend across this change is not comparable on tokens, interventions or gap hours.
- **Three counters of the `/mine-sessions` scan stopped misleading its reader (I972).** An edit followed by its verification is marked `[same message]` instead of `[ordered]`, and section E counts how often the pair took two messages and how often one. The unused-list counter also knows `delete_symbol`, `gate`, `resx_set`, `workspace_status` and `xaml_validate`. Edits that remove assertions are also reported as `never re-added later`, so a helper extraction no longer reads as weakening. Covered by `test_scan.py`.
- **Response format: `read_text` numbers the first line, every tenth line and each jump, with or without `verbose=true`, and a ranged `.cs` read keeps its blank lines (I968).** `verbose=true` used to number every line. A line range of a `.cs` file now needs no `verbose=true`; `.json`, `.csproj`, `.xaml` and similar files still drop blank lines by default and say `condensed=true - blank lines dropped; verbose=true keeps them`. Covered by `ReadText_OfACSharpRange_KeepsBlankLinesAndNumbersTheFirstLineEveryTenthAndEachJump`, `ReadText_OnTheWidestFile_NumbersEveryTenthLineInBothModes`, `ReadText_OfAJsonRangeWithBlankLines_SaysItIsCondensedAndAVerboseReadDoesNot` and `KeepsBlankLines_IsTrueWhereABlankLineCarriesMeaning`.
- **Response format: a green `run_tests` whose output stream stayed open still opens with `run_tests PASSED` (I959).** The stream warning moves below the verdict instead of replacing it with the full `0 failures` report. Covered by `RenderTest_ForAGreenRunWhoseOutputStreamStayedOpen_LeadsWithThePassedVerdictAndWarnsBelowIt` and `RunTests_OnATestingPlatformSolutionWithATestSelector_RunsOnlyThatClass`.
- **Response format: `STALE` on a `build` or `run_tests` scoped with `project=` or `projects=` counts only what that run builds (I967).** A `.cs` file that only projects outside the run compile no longer makes the verdict stale; beside files that do count it is folded into `N outside this run's projects`. Every other file kind, a file no loaded project compiles, and every whole-solution run count as before. Covered by `Outside_NamesOnlyTheSourceNoProjectOfTheRunCompiles`, `Outside_ForAnAnalyzerProjectReferencedWithoutItsOutputAssembly_IsEmptyBecauseTheRunBuildsIt`, `Outside_ForARunWhoseProjectsAreNotAllKnown_IsEmptySoEveryDocumentStillCounts`, `StaleNote_WhenTheRunsProjectsCompileOnlyOneOfTheWrittenDocuments_NamesItAndCountsTheRestAsOutside`, `InvokeAsync_WhenTwentyDocumentsWrittenMidRunAllLieOutsideItsProjects_LeavesTheVerdictUntouched` and `RunTests_OfOneProject_EndsStaleOnlyWhenAnEditMidRunTouchesAProjectItBuilds`.
- **Response format: a red `run_tests` verdict ends with a bare `next: rerun_failed` (I971).** It used to repeat the test names the failure blocks above it already carry; the bare call replays every remembered failure. Covered by `RenderTest_ForARedRun_EndsWithTheBareRerunFailedCall`.
- **Response format: the diff headers of a `dryRun=true` or `verbose=true` C# edit are workspace-relative (I955)**, `--- src/Fixture.Trading/OrderService.cs` instead of the absolute path; `solution_add_project` and `solution_remove_project` print the solution's file name. Covered by `RenameSymbolDryRun_AcrossFiveFiles_PrintsWorkspaceRelativeDiffHeadersUnderItsBudget` and `SolutionRemoveProjectDryRun_PrintsTheSolutionNameInItsDiffHeader`.
- **Response format: an edit applied with `allowErrors=true` says which compile errors it introduced (I963).** The text lands first, then the answer gains `WARNING introduced errors=+N, landed by allowErrors=true` and the first five errors; a count that fails answers `errors=uncounted` and the edit stays. `edit_text allowErrors=true` now goes through the same path, and `dryRun=true allowErrors=true` is still the cheap diff. A rollback with no specific fix offers `allowErrors=true` only when an error names something nothing declares yet (`CS0103`, `CS0117`, `CS1061`). Covered by `AnEditAppliedWithAllowErrors_LandsAndNamesTheErrorsItIntroduced`, `IntroducedAsync_WhenTheDiagnosticPassIsCancelled_SaysTheEditLandedInsteadOfThrowing`, `Introduced_CountsEveryNewOccurrenceAndNamesTheFirstFive`, `CompileRegression_WithNoHintAndANameNothingDeclaresYet_OffersTheOverride` and `CompileRegression_WithNoHint_KeepsTheGenericRemedy`.
- **Response format: an `edit_text edits=` batch keeps what it could not apply (I961).** A batch of more than 25 entries applies the first 25 and holds the rest instead of being refused, and an answer with a `FAILED edit N` ends with a `retryWith=` token holding only the entries that did not land. Send the token with a corrected `oldText=`, or with `edits=[{oldText}, ...]` in the held order when it holds several. A held `occurrence=` is refused until it is counted again. A replay no longer implies `force=true`. Covered by `EditText_WithAFailedEntry_HoldsItAndTheTokenWithACorrectedOldTextLandsOnlyThatEntry`, `EditText_WithTwoFailedEntries_TakesTheCorrectionsInOrderAndRefusesATopLevelOne`, `EditText_WithMoreEditsThanTheCap_AppliesTheFirstTwentyFiveAndHoldsTheRest` and `EditText_WithAnOccurrencePastTheCap_IsNeverReplayedOnARecountedOrdinal`.
- **An `edit_text` batch with one missing anchor no longer edits the wrong occurrence (I961).** The other entries' `occurrence=` was then counted on text the batch had already changed, so `occurrence=2` replaced the third match. Covered by `EditText_WhenOneEntryMisses_StillCountsTheOthersOccurrencesOnTheOriginalText`.
- **`edit_text oldText=` may skip its middle (I969).** A line of only `...` stands for every line up to the next match of the text below it. A literal match is tried first, two possible spans are refused with both line ranges, and the answer says how many lines were replaced. Covered by `EditText_WithAnElidedMiddle_ReplacesThroughTheNextMatchAndSaysHowManyLines`, `EditText_WithAnElidedMiddleThatFitsTwoSpans_IsRefusedNamingBothAndOccurrencePicksOne`, `EditText_WithAnElidedMiddleOnACompiledFile_GoesThroughTheCompileGate`, `Find_ForAnAnchorWhoseMiddleIsElided_SpansToTheNextMatchOfItsLastLines`, `Find_ForALiteralLineOfThreeDots_MatchesItExactlyBeforeItStandsForAnything`, `Find_ForAnElidedAnchorWithTwoPossibleSpans_ReportsBothSoTheEditIsRefused` and `Find_ForAnElidedAnchorWithAMissingOrSecondGap_StaysUnmatched`.
- **Response format: the server holds up to 128 `retryWith` tokens instead of 16 (I956).** Subagents share one server, so one caller's previews used to push out another's token within minutes. Held text is capped at 4 Mi characters, oldest first, and an expired token now answers `expired - N newer issued since, and at most 128 are held`. Covered by `Recall_OfATokenBehindFortyNewerOnes_StillHoldsWhatItWasIssuedFor`, `Recall_WhenTheHeldTextOutgrowsItsBudget_DropsTheOldestAndKeepsTheNewest`, `Unknown_ForAnExpiredToken_SaysHowManyNewerOnesWereIssued` and `ReplaceSymbol_RetriedAfterTwentyNewerTokens_StillReplaysTheHeldDeclaration`.
- **`replace_symbol` takes `path=` beside `symbolIds=` (I958).** Every short name of the batch is resolved inside that file first, and the `retryWith` token keeps the path. `append=true` with a path the token does not hold is refused. Covered by `ReplaceSymbol_WithAPathHintBesideSymbolIds_ResolvesEveryShortNameInsideThatFile` and `ReplaceSymbol_AppendingBesideAPathTheTokenDoesNotHold_IsRefused`.
- **The post-batch hook says when an edit and its run took two messages (I962).** After a message holding only `run_tests` or `build` that follows one holding only `.cs` edits, it says to send both in one message next time, edit first. Held-out sessions stay silent. Covered by `RunAsync_ForARunSentOneMessageAfterAnEdit_SaysToSendBothInOneMessage`, `RunAsync_ForAHeldOutSession_LogsTheEditRunPairAndInjectsNothing`, `RunAsync_ForARunAfterAnythingButALandedCodeEdit_InjectsNothing`, `RunAsync_WhenTheEditAndItsRunShareOneMessage_InjectsNothing` and `EveryToolTheNudgePairs_IsDeclaredWithoutAReadOnlyHint_SoTheClientRunsThemInOrder`.
- **Response format: a read-only tool binds a misnamed parameter that can mean only one thing, and the answer ends `bound contextLines -> context` (I970).** The call used to be refused. Tools that write, `build` and `run_tests` still refuse an unknown name. Covered by `SearchText_WithContextLines_BindsItToContextAndSaysSo`, `FindUsages_GivenNameForItsSymbol_BindsItAndSaysSo`, `AReadTool_GivenANameWithTwoMeaningsATakenOneOrTheWrongType_IsStillRefused` and `Call_WithANearMissNameOnAReadTool_BindsItExactlyAsTheServerWould`.

### Fixed

- **The guard no longer reads the body of a quoted heredoc that `cat` writes to a file outside the tree (I960).** A script whose body named the assigned variable (`S <`) or read a variable path (`cat "$L/$1.lock/x"`) was denied. An unquoted heredoc, one fed to a shell, and a script the same command then runs are judged as before. Covered by `Guard_ForAQuotedHeredocWrittenToAFileOutsideTheTree_NeverReadsItsBody` and `Guard_ForAHeredocTheShellExpandsOrRunsOrThatLandsInTheTree_StillDeniesIt`.
- **The guard keeps a variable's literal path beside a counter loop, and reads `local`, `declare`, `export` and `readonly` as assignments (I964).** A second binding of one variable, such as `n=$((n+3))`, no longer discards every other one. A variable that is itself bound twice still counts as unproven. Covered by `Guard_ForAVariableAssignedOutsideTheTreeBesideACounterLoopOrADeclaration_AllowsTheRead` and `Guard_ForADeclaredOrLoopedVariableThatMayLandInTheTree_StillDeniesTheRead`.
- **`workspace_status guards=` and the hook agree on `$HOME` inside an assignment (I965).** It expands to the user profile in both, whether or not the process holds `HOME`. Covered by `Guard_ForAnAssignmentHoldingHome_AnswersTheSameWhetherOrNotTheProcessHoldsHome`.
- **The default field naming pattern accepts `_camelCase` (I966).** `TERSE107` no longer warns about one leading underscore on a field. A project `naming` entry still decides. Covered by `DefaultFieldPattern_AcceptsCamelCaseWithAtMostOneLeadingUnderscore`.
- **`rename_symbol renameFile=true`, `move_type_to_file` and `delete_symbol` retry a briefly locked delete on Windows instead of failing.** When another process held the old file for a moment, the type moved to its new file and the old one stayed, so the solution declared the type twice and the call answered `ERROR FileLocked`. That was what turned the windows CI leg red for this release: 57 E2E tests failed after it. The delete is now retried for up to about 1.4 s, and a file that stays locked is reported as `WARNING kept <path> - deleting it failed: …` rather than thrown. Covered by `RenameSymbol_WithRenameFile_WhenTheFileItRetiresIsBrieflyHeld_StillDeletesIt`, `DeleteAsync_WhenTheFileIsBrieflyLocked_RetriesUntilTheDeleteLands` and `DeleteAsync_WhenTheLockNeverClears_AnswersTheLastFailureAfterEveryAttempt`.

## [0.86.0] - 2026-11-28
### Added

- **Three count rules join the code policy, each `warn` by default (I954): `TERSE115 duplicatedLiterals`, `TERSE116 fieldsPerType` and `TERSE117 localsPerMethod`.** A string literal of 5 or more characters used 3 or more times in one top-level type (Sonar S1192's defaults; attribute arguments and literals spanning a line break are not counted) answers `"<text>" N times reaches 3` (the text clipped at 60 characters); a type declaring more than 15 fields (constants and static readonly not counted) answers `N fields exceeds 15`; a method declaring more than 15 locals (a lambda or local function owns its own, test methods are skipped) answers `N locals exceeds 15` (NDepend's defaults). Like every scored rule they are off with no `policy` section and report only what an edit introduces. Covered by `PolicyCountRuleTests` (18 cases on each threshold edge, `Inspect_ForALongRepeatedLiteral_ClipsTheTextItEchoes` among them) and `AddMember_WithAStringLiteralUsedThreeTimes_IsRolledBackNamingTerse115`, `AddMember_WithFieldsThatTakeTheTypePastFifteen_IsRolledBackNamingTerse116` and `AddMember_WithAMethodDeclaringSixteenLocals_IsRolledBackNamingTerse117`.
- **`get_diagnostics` takes `paths=`, `get_type_outline` takes `type=`, and `xaml_find` takes `path=` (I950).** `paths=` is read as `analyze` reads it - `path` first, at most 10, OR-ed into one `{a,b}` scope, a blank, comma or brace entry still refused - and `get_diagnostics path=` now takes a file, a directory or a glob, answering `InvalidArgument ... matches no document` when the scope selects nothing; a plain file path scopes exactly as before. `type=` binds to `symbolId`. `xaml_find path=` keeps the matches under a .xaml file, a directory or a glob and refuses a scope holding no XAML. Covered by `Apply_ForGetDiagnosticsPaths_JoinsPathAndEveryEntryIntoOneBraceScope`, `Apply_ForGetDiagnosticsPathsWithOneEntry_BindsItToPathUnchanged`, `Apply_ForGetDiagnosticsPathsCarryingABraceABlankOrMoreThanTen_LeavesThemForTheBinderToRefuse`, `Apply_ForGetTypeOutlineType_RenamesItToSymbolId`, `GetDiagnostics_WithPaths_ScopesToTheOrOfEveryEntryAndRefusesAScopeMatchingNothing`, `GetTypeOutline_GivenTheTypeSpellingOfItsSymbolId_OutlinesTheNamedType` and `XamlFind_WithAPathScope_KeepsOnlyTheMatchesUnderItAndRefusesAScopeWithNoXaml`.
- **`workspace_status verbose=true` tells this server's live heap from its garbage and makes the I943 sweep observable (I945).** The memory line ends `; this server's managed heap allocated=<MB> survivedLastGc=<MB> fragmented=<MB> committed=<MB> lastGc=gen<N>#<index> (<full|full, compacted|ephemeral - gen2 garbage still counts as survived>) reclaims=<n> deferred=<n>`: `allocated` is `GC.GetTotalMemory(false)`, garbage included; `survivedLastGc` is the last collection's heap minus its fragmentation, an upper bound on live; before any collection it says nothing is known live; `deferred` counts the sweep ticks that saw 2 GB of growth with a call in flight. Other terse processes keep their resident-only figure. Covered by `HeapReadingTests` (5 cases), `DropIdleCompilations_WhileACallIsInFlightAndTheHeapGrewByGigabytes_CountsTheReclaimItDeferred`, `DropIdleCompilations_WhileACallIsInFlightAndTheHeapIsSmall_DefersNothing`, `DropIdleCompilations_WhenItReclaims_CountsNoDeferral` and `WorkspaceStatus_Verbose_SplitsThisServersHeapIntoSurvivedAndAllocatedAndCountsTheSweep`.

### Changed

- **Response format: a `find_usages symbolIds=[...]` entry naming 2-5 overloads of one member answers every overload under that entry instead of `NOT_RESOLVED` (I936)**, the same `N overloads` block the single-id form answers since I924, counted as answered in `N/T symbols`; with `impact=true`, and for a name declared by different types, the entry still answers `NOT_RESOLVED`. Covered by `FindUsages_WithSymbolIdsNamingAnOverloadedName_AnswersEveryOverloadUnderThatEntry`.
- **Response format: `workspace_status tools=true` prices the working-tree surface against its budget (I940).** In a workspace that declares `TerseSharp.Core.ToolSurfaceBudget`, the estimate ends `budget HEURISTIC surface <tokens>/<budget> left=N` and one `  <tool> <tokens>/<headroom> left=N` line per pinned `<Tool>Headroom` constant; a line the estimate breaks reads `over=N BREAKS`. `ToolCensus` and `BacklogClosureE2ETests` now assert against those constants instead of their own literals. Covered by `Render_WithADeclaredBudget_PricesTheSurfaceAndEveryHeadroomAgainstIt_AndNamesTheOneItBreaks`, `Render_ForADescriptionThatGrowsTheSurfacePastItsBudget_NamesTheBreakAndPricesAnUndeclaredHeadroomFromTheRunningServer`, `DeclaredAsync_ReadsTheWorkingTreesBudgetConstants_AndMapsEveryHeadroomToItsToolName`, `DeclaredAsync_ForAWorkspaceThatDeclaresNoBudget_IsNull`, `EstimatedAsync_InAWorkspaceDeclaringTheBudget_PricesTheWorkingTreeSurfaceAgainstIt_AndNamesABrokenHeadroom` and `EveryPinnedHeadroom_NamesAnAdvertisedTool_AndHoldsOnTheRunningSurface`.
- **Response format: the shipped `SKILL.md` budget stamp says how much text to cut (I946)** - `budget=27200 used=27302 over=102 cut=405 chars`, `cut` being the exact characters above the 4-per-token ceiling, CRs excluded. Covered by `Stamp_OverTheBudget_SaysByHowMuch`, `Stamp_OverByAPartialToken_CutsTheExactCharactersAboveTheCeiling` and `Stamp_AtTheCeilingWithCarriageReturns_StaysOnTheLeftForm`.
- **Response format: the batch steer names `tests=` for `run_tests` calls that share a project, and the `PostToolBatch` hook carries the filled plural call too (I951).** Two `run_tests` calls that differ only in `test` answer `2 run_tests calls in a row - these are ONE call: tests=["A", "B"]`; a call already carrying `tests=` counts as batched. `terse guard --post-batch` keeps each session's previous single terse call in `~/.terse/batch-run/<session>` and, on the second single call of the same tool and mode, injects the same filled line as context beside the next turn - only in I931 nudge-arm sessions, with both arms logged to `~/.terse/batch-plural.log`. Covered by `Steer_ForTwoRunTestsCallsSharingAProjectThatDifferOnlyInTest_NamesTheTestsBatch`, `Steer_ForTwoRunTestsCallsNamingATestInDifferentProjects_SaysNothingBecauseTestsTakesOneProject`, `Steer_ForTwoRunTestsCallsThatDifferOnlyInProject_StillNamesTheProjectsBatch`, `Steer_ForARunTestsCallAlreadyCarryingTests_SaysNothingAndBreaksTheRun`, `RunAsync_ForASecondSingleReadOfTheSameTool_InjectsTheFilledPluralCallBeforeTheNudge`, `RunAsync_ForTwoSingleRunTestsCallsSharingAProject_InjectsTheTestsBatchAlone`, `RunAsync_ForAHeldOutSession_InjectsNoPluralCallButLogsItHeld`, `RunAsync_WhenABatchOfTwoCallsSitsBetween_ForgetsTheRunAndInjectsNoPluralCall` and `RunAsync_ForAThirdSingleCallOfTheSameRun_InjectsThePluralCallOnlyOnce`.
- **The folder-rules hook turns a write below unseen nested rules into a dry run instead of a denial (I953).** A `write_text`, `edit_text`, `replace_symbol`, `replace_symbol_body` or `add_member` below a `CLAUDE.md` the session has not seen is rewritten to `dryRun=true` with the rules in the same answer, so the compliant retry is the preview's `retryWith=` token instead of the whole payload; rules over the 10 000-character context cap, `edit_text` moves, `write_text delete=`/`ref=`/`stage=` (which mint no token) and the resx/xaml/razor writers still deny. `edit_text dryRun=true` that lands now ends `retryWith=rN applies this preview`, like `write_text`. Covered by `PreToolUse_ForAPreviewableWriteBelowUnseenRules_RunsItAsADryRunCarryingTheRules`, `PreToolUse_ForAPreviewableWriteAfterItsConvertedBatchEnds_AllowsTheRealWrite`, `PreToolUse_ForParallelPreviewableWritesBelowUnseenRules_ConvertsEachWithTheRules`, `PreToolUse_ForAPreviewableWriteBelowRulesOverTheContextCap_DeniesWithTheWholeRulesInstead`, `PreToolUse_ForAnEditTextBelowUnseenRules_ConvertsItAndAToPathMoveIsStillDenied`, `PreToolUse_ForAWriteTextModeThatMintsNoToken_StillDeniesWithTheRules` and `ATokenMintedOnAColdWorkspace_IsTheLastLineOfTheAnswerAloneOnIt`.
- **Response format: a string-literal change in a member attribute the compiler gives no meaning gates the edited project only, `gate=project` (I937).** A changed `[Description]` text or any attribute outside `System`, `System.*` (except `System.ComponentModel`), `Microsoft.CodeAnalysis*` and `Windows.Foundation*` no longer widens the gate to every dependent, provided every dependent's generated documents come out byte-identical; `[Obsolete]`, `[Experimental]`, `[Conditional]`, assembly, parameter and accessor attributes still widen it. Covered by `Masked_ComparingTwoVersions_IsBodyOnlyExactlyWhenOnlyAMemberAttributeStringLiteralMoved`, `Changed_NamesOnlyTheAttributeWhoseLiteralMoved`, `Inert_ForAnAttributeClass_IsTrueOnlyOutsideTheNamespacesTheCompilerInterprets`, `EditText_ADescriptionLiteralChangeWithADependentProject_GatesTheEditedProjectOnly` and `EditText_AnObsoleteErrorMessageChangeWithADependentCaller_StillGatesTheDependentAndNamesItsError`.
- **Response format: the compile-gate timing line says why the baseline cost what it did, and a gate never re-diagnoses a compilation an earlier gate already diagnosed (I952).** `realizeMs` was the baseline diagnostics pass, re-run in full on every edit although the next gate starts from the very solution the last one diagnosed; compiler diagnostics are now cached per `Compilation` once a caller's own, cancellable pass completes, the line gains `realize=cached|warm|load|idle|pressure|invalidated|external|none`, and after a committed `gate=project` edit the skipped dependents are diagnosed in the background, never displacing a pending full rewarm after a drop. Covered by `CompilerAsync_CalledTwiceOnOneCompilation_DiagnosesItOnceAndSaysSo`, `CompilerAsync_WithACancelledToken_CachesNothingAndALaterCallDiagnoses`, `Warm_WhenANarrowedEditQueuesItsDependentsAfterADrop_StillRealizesEveryProject`, `Realization_Name_SaysWhyTheBaselineWasColdOrThatItWasNot`, `Appended_OverTheThreshold_AddsOneLineNamingEveryPhaseTheScopeAndTheProjectCount`, `DropIdleCompilations_OnAnIdleWorkspace_RecordsAnIdleDiscard`, `Cause_OfASqueezedDropBeforeItsIdleTimeout_IsPressureAndOtherwiseIdle`, `Warm_AfterQueueWarm_DiagnosesTheQueuedProjectsInTheBackground` and `EditText_ASecondGateOverTheSameSolution_FindsTheBaselineAlreadyDiagnosed`.
- **A git-keyed `analyze`, `get_diagnostics` or `gate dryRun` resolves its base ref once per worktree, not once per loaded workspace (I942).** Workspaces whose git layout shares one own git directory (a solution and a fixture inside it) share one `rev-parse` per pass; linked worktrees of one repository are deliberately not shared, because `HEAD` and per-worktree refs resolve per worktree, and a ref naming a path keeps the workspace root as its scope. Covered by `Scope_ForTwoWorkspacesOfOneWorktree_IsTheirSharedOwnGitDirectory`, `Scope_ForTwoLinkedWorktreesOfOneRepository_DiffersBecauseEachHasItsOwnHead`, `Scope_ForARefNamingAPath_IsTheWorkspaceRootBecauseThePathResolvesAgainstIt`, `Scope_WithNoGitLayout_IsTheWorkspaceRoot`, `ResolveAsync_ForASecondWorkspaceOfAWorktreeAlreadyResolved_AnswersTheSharedCommitWithoutSpawningGit` and `ResolveAsync_ForARefNamingAPath_NeverAnswersAnotherWorkspacesCommit`.


### Fixed

- **A long session no longer sits on gigabytes of collectable garbage, and memory pressure is judged against memory that is actually free (I943).** A full dump of a 0.85.0 server at 7.4 GB committed held **7.147 GB managed of which only 1.653 GB was reachable** - 5.49 GB, 77 %, was uncollected garbage - beside two legitimately loaded worktrees of a 148-project tree and 51 realized project compilations; a live sibling held 2.70 GB gen2 live beside 1.48 GB of gen2 fragmentation, which only a compacting collection returns. The idle sweep was the process's only reclamation path and it did nothing at all: it returns immediately while the registry has served a call inside the idle window - which for an active session is always - and its pressure escape hatch compared this process's own managed heap against `max(2 GB, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 5 * 3)`, **measured at 38.35 GB on a 64 GB box**, a number one server never reaches; so 12 live servers held 13.1 GB while the machine sat at 46.0 of 63.9 GB and none of them considered itself pressured. The sweep now hands the garbage back while the session is active - a compacting `Reclaim()`, only with no call in flight, and without dropping a single compilation - once the heap has grown 2 GB past the last sweep, so it is self-limiting rather than per-tick; and pressure is re-read live from `GCMemoryInfo` as 60 % of what this process could still hold (free memory plus its own heap) or the GC's own high-memory-load threshold, keeping the 2 GB floor. Covered by `UnderPressure_WhenTheMachineIsNearlyFull_IsTrueWhereThreeFifthsOfTotalRamWouldNeverBeReached`, `UnderPressure_BelowTheFloorOrWithRoomToGrow_IsFalse`, `Headroom_WithoutALoadReadingOrAtTheOverflowEdge_StaysWithinWhatTheGcMayUse`, `HighLoad_WithoutAThresholdReading_IsFalse`, `DropIdleCompilations_WhileTheSessionIsActiveAndTheHeapGrewByGigabytes_ReclaimsWithoutDroppingAnything`, `DropIdleCompilations_WhileTheSessionIsActiveAndTheHeapIsSmall_ReclaimsNothing`, `DropIdleCompilations_WhileACallIsInFlight_ReclaimsNothing` and `DropIdleCompilations_AfterAReclaim_WaitsForTheHeapToGrowAnotherTwoGigabytes`, which replace the test that pinned the unreachable constant.
- **`mine-sessions` no longer counts harness `<task-notification>` records as user interventions (I949).** The M2 script treated a prompt as expanded only when it STARTED with the tag, so 128 of 129 short strings matching the `gate reminder` cue in the week to 2026-11-28 were task notifications - 60 of the 118 interventions. A prompt is now expanded when it contains the tag anywhere, and `expanded-prompts=` prints beside `interventions=`; the intervention trend is not comparable across this fix.
- **A `retryWith=` token is the last line of its answer again, alone on it (I939).** The `compilations=realized`, `NOTE queued`, lease, resolved-from-name, housed-workspace and `UPDATE` notes now go above a trailing token instead of after it. Covered by `Appended_KeepsATrailingRetryTokenTheLastLineAndAppendsEverythingElse`, `Appended_StackedByEveryDecorator_LeavesTheTokenAloneOnTheLastLine`, `Queued_ForAnAnswerEndingInARetryToken_PutsTheNoteAboveTheToken`, `EveryToolThatTakesARetryToken_HasAProbe` and `ATokenMintedOnAColdWorkspace_IsTheLastLineOfTheAnswerAloneOnIt`.
- **`edit_text` no longer rewrites the prefix of a longer word through a re-indented anchor's last line (I938).** An anchor ending `bar: 1` matched `  bar: 10` and replaced only `bar: 1`; the tail is now refused when its last character and the next file character are both identifier characters, the fence I917 put on the head. A `-` still fences neither side. Covered by `Find_ForADedentedAnchorWhoseLastLineIsAPrefixOfALongerIdentifier_StaysUnmatched`, `Find_ForADedentedAnchorWhoseLastLineEndsAtAnIdentifierBoundary_StillMatchesThroughTheLinePrefix` and `Find_ForADedentedAnchorWhoseFirstLineIsTheTailOfAKebabKey_StillMatchesMidLine`.
- **The guard no longer judges a read of a variable a keyword-led statement reassigns from its earlier value (I935)**, so `L=/tmp/ci; for f in a; do L=src; cat "$L/README.md"; done` is denied; **and a brace list longer than the 32-alternative expansion cap counts as possibly naming source (I941)**, so `cd /tmp/x && cat {a1,…,a32,b.c}s` is denied. Covered by `Guard_ForAReadOfAVariableAKeywordLedStatementReassigns_StillDeniesIt`, `Guard_ForAReadOfAVariableAssignedOnceOutsideTheTree_StillAllowsIt`, `Guard_ForABraceListWhoseSourceAlternativeLiesPastTheExpansionCapOutsideTheTree_DeniesIt` and `Guard_ForABraceListUnderTheExpansionCapNamingNoSourceOutsideTheTree_StillAllowsIt`.
- **`search_text` and `search_regex` no longer answer `0 matches` for an absolute `path=`/`glob=`/`paths=` entry (I944).** A file or directory outside every loaded workspace is searched in place and tagged `outside-workspace`, like `root=`; an absolute path not on disk answers `DocumentNotFound` naming it; an outside entry among several `paths=` is refused by name; an absolute path inside the workspace now matches its file. Covered by `AbsoluteSearchScopeTests` (7 cases), `SearchTextAndSearchRegex_WithAnAbsoluteFileOutsideEveryWorkspace_ReadItInsteadOfAnsweringZero`, `SearchText_WithAnAbsoluteDirectoryOutsideEveryWorkspace_SearchesEveryFileUnderIt`, `SearchText_WithAnAbsolutePathThatIsNotOnDisk_IsRefusedByNameInsteadOfAnsweringZero`, `SearchText_WithAnOutsidePathAmongSeveralPaths_IsRefusedByName` and `SearchText_WithAnAbsolutePathInsideTheWorkspace_MatchesThatFile`.
- **Two `workspace_status` token-budget tests no longer fail on a machine running a day-old terse server, or when they run before any test that lists the tools (I947).** `WithoutAssetWarnings` also strips the ambient stale-server and crash-record warnings, and `WorkspaceStatus_KeepsItsTelemetryBehindVerbose` and `WorkspaceStatus_WithNoMappedAnalyzers_GainsNothingFromTheMappedCounter` list the tools first.
- **`RunTests_OnATestingPlatformSolutionWithATestSelector_RunsOnlyThatClass` accepts either green verdict form at the start of the answer (I948)**, so a green run whose condensed form is withheld by a caveat no longer reads as red; it still requires `passed=3` and `total=3`.

## [0.85.0] - 2026-11-20

### Added

- **`workspace_status verbose=true` counts unloaded or evicted workspaces that are still alive (I920)** - `OK   retired: retired=0 alive` after the memory line, or `FAIL retired: retired=N alive after a compacting collection` once a compacting collection could not free them, so the leak class behind I919 is diagnosed in one call instead of a 12.6 GB dump. No collection is forced when nothing retired is alive. Covered by `Retained_WithNothingRetired_AnswersZeroWithoutCollecting`, `Retained_ARetiredObjectStillReferenced_IsCountedOnceAfterOneCollection`, `Retained_ARetiredObjectNothingReferences_IsGoneAfterACollection` and `WorkspaceStatusVerbose_AfterAnUnloadAndReload_CountsNoRetiredWorkspaceStillAlive`.
- **A server crash leaves a record, and the next `workspace_status` names it (I928).** `serve` appends an unhandled exception to `<terse home>/.terse/crash.log` (UTC time, pid, version, `terminating=`, working set and the exception with its stack), and `workspace_status` warns `WARNING terse crashed at <utc>Z - read_text <path> ...` for a record under 7 days old. A normal exit writes nothing; a stack overflow, `FailFast` or an OS kill still cannot be recorded in-process. Covered by `Describe_ACrashTwoDaysOld_NamesItsTimeAndTheFileToRead`, `Record_CarriesTheTimeProcessVersionMemoryAndTheWholeException`, `Append_TwoRecords_LandInOrderInTheCrashLogUnderTheHome` and `WorkspaceStatus_WithACrashRecordUnderTheHome_NamesItAndTheFileToRead`.
- **A slow `search_text` or `search_regex` says which phase spent the time (I926).** An answer slower than 10 s ends with `timing index=<ms> scan=<ms> files=<n>` - fetching or rebuilding the path index plus selection, then the parallel scan. `TERSE_LISTING_TIMING_MS` sets the threshold for this and `changed_files`. Covered by `Appended_OverTheThreshold_AddsOneLineNamingTheIndexAndScanPhasesInWholeMilliseconds` and `SearchTextAndSearchRegex_OverTheSlowThreshold_EndWithOneTimingLineNamingTheIndexAndScanPhases`.
- **A slow compile-gated edit says which phase spent the time (I929).** An edit through the compile gate slower than 10 s (`TERSE_GATE_TIMING_MS`) ends with `timing totalMs= diffMs= shapeMs= realizeMs= compileMs= hintsMs= policyMs= applyMs= gate=project|dependents|none projects=N`; `dependents` means the gate widened to every dependent project, which an attribute, constant or signature change, or any file declaring a struct, always does. Covered by `Appended_OverTheThreshold_AddsOneLineNamingEveryPhaseTheScopeAndTheProjectCount` and `EditText_OnACsFileOverTheSlowThreshold_EndsWithOneTimingLineNamingEveryPhaseAndTheProjectScope`.
- **The `PostToolBatch` batch nudge is back, behind a per-session hold-out (I931).** `terse guard --post-batch` injects one sentence after a batch of exactly one read-only terse call, only in sessions whose `session_id` hashes even (first byte of UTF-8 SHA-256); odd sessions are held out, so both arms run concurrently and a nudge never leaks into a held session. Every eligible batch appends `<utc> <session_id> <tool_use_id> nudged|held` to `~/.terse/batch-nudge.log`, which `mine-sessions` reads. Covered by `IsHeldOut_IsTheParityOfTheFirstSha256ByteOfTheSessionId`, `Classify_ForEveryBatchOfOneSession_KeepsThatSessionsArm`, `InstalledPostToolBatchCommand_RoutesToTheNudge_AndNudgesANudgeArmSession` and `GuardPostBatch_AfterOneTerseRead_NudgesOnlyTheNudgeArmSessionAndLogsBoth`.

### Changed

- **The guard now judges Claude Code's `PowerShell` tool, not only `Bash` (I932).** `terse install --guard` registers the `PreToolUse` hook on `Read|Write|Edit|MultiEdit|NotebookEdit|Grep|Glob|Bash|PowerShell`, and the next `terse serve` rewrites an older install. A `PowerShell` command is judged by the same rows and the same .NET-tree scope as `Bash` (`Get-Content`, `Select-String`, `Get-ChildItem`, a bare `Start-Sleep`); a backtick escape or line continuation is resolved, `Set-Location`/`sl`/`chdir`/`Push-Location`, `-Path`/`-LiteralPath` and `$env:NAME` are read as their Bash spellings, a here-string or a `<#` comment is allowed unjudged, and a PowerShell batch is never rewritten - one mixing a replaced part with others is denied whole. Covered by `Inspect_ForAPowerShellGetContentOfACSharpFile_DeniesItNamingTheOutline`, `Inspect_ForAPowerShellGetContentOfAFileOutsideTheTree_AllowsIt`, `Inspect_ForABarePowerShellStartSleep_DeniesIt`, `Inspect_ForAPowerShellWaitThatWatchesTheProcess_AllowsIt` `Guarded_RegistersThePreToolUseGuardOnThePowerShellTool`, `Inspect_ForAPowerShellGetContentOfACSharpFileBesideABacktickEscape_DeniesIt`, `Inspect_ForAPowerShellSetLocationIntoTheTreeThenGetContent_DeniesIt` and `Inspect_ForAPowerShellSetLocationOutOfTheTreeThenGetContent_AllowsIt`.
- **Response format: `find_usages` given a name matching 2-5 overloads of one member answers every overload instead of `AmbiguousSymbol` (I924)**, each under an `overload <Type.Member(Params)>` line, opening with `N overloads`. A name declared by different types, `impact=true` and an ambiguous `symbolIds=` entry keep the old answer. Covered by `FindUsages_ForAnOverloadedNameWithNoParameterList_AnswersEveryOverloadUnderItsOwnLine`.
- **`analyze`, `get_diagnostics` and `gate dryRun=true` with `baseRef=` now replay `UNCHANGED` (I925).** The replay key of a git-narrowed call adds the git state `changed_files` trusts (HEAD, the index, packed-refs, HEAD's ref) plus the commit `baseRef` resolves to in every loaded workspace; any unknown state runs the call, and an answer is remembered only when that key did not move during the run. A `sinceLast=true` answer is no longer replayed for a plain `analyze`. Covered by `Analyze_WithABaseRefRepeatedWithNoWriteAndNoGitMove_ReplaysUnchangedAndRunsAgainOnceThatRefMoves`, `Analyze_WithBaseRefHeadRepeatedAfterAWrite_RunsAgainInsteadOfReplaying` and `GitKey_WhenTheRefResolvesToAnotherCommit_Differs`.
- **Response format: a `TERSE114` refusal on a file carrying Large File names the exit in its `fix:` line (I914)** - `; the file carries Large File, which no addition to it can clear - put the new members in a new file, a partial of the type when they need its private members` - driven by the scored smells, so it appears even when Large File is not among the three named. Covered by `Inspect_ForALargeFileWhoseLargeFileSmellIsNotAmongTheNamedThree_StillNamesTheNewFileExitInTheFixLine` and `Inspect_ForAnUnhealthyFileUnderAThousandLines_KeepsTheFixLineWithoutTheNewFileExit`.
- **Response format: a fresh `load_workspace` of a path this server evicted says so (I930)** - `evicted <age> ago by the load of <solution> - at most N workspace(s) stay loaded (--max-workspaces or TERSE_MAX_WORKSPACES raises it), so this load paid in full again`; the last 16 evictions are remembered, and a load after a server restart carries no note. `reload=true` still always runs. Covered by `LoadAsync_OfAPathTheLimitEvicted_NamesWhenAndByWhichLoadItWasEvicted`, `Describe_AnEvictionNinetySecondsOld_NamesTheAgeTheEvictingLoadAndTheLimit` and `LoadWorkspace_OfAPathTheLimitEvicted_NamesWhenAndByWhichLoad`.

- **Response format: `gate` skips a path no project compiles as C# instead of refusing the call.** A Stop hook that demanded `gate paths=[23 .resx files]` after a `resx_set` sweep could never be satisfied: 23 paths broke the 10-path cap, ten answered `matches no document`, one answered `DocumentNotFound`. A `.resx`, `.xaml`, `.razor` or other existing non-C# file is now set aside before the cap is counted: alone it answers `skipped  N file(s) no project compiles as C# - resx_validate checks N`, beside C# files the verdict gains a `skipped N file(s) ...` line naming the validator per kind. Covered by `Gate_OverResourceFilesAlone_SkipsThemNamingTheirValidatorInsteadOfRefusing` and `Gate_OverElevenPathsOfWhichEightAreResourceFiles_GatesTheThreeSourceFilesAndSkipsTheRest`.
- **Response format: an applied edit beside pre-existing errors names the files holding them.** `errors=+0 (12 in scope)` gave no way to tell whose 12 they were; the counter is now followed by `errors in scope: <file> N, <file> M, <file> K +J more file(s)`, ranked by count. Covered by `AnEditBesidePreExistingErrors_NamesTheFileThatHoldsThem` and `ErrorSitesTests`.
- **A rollback whose only new errors are members nothing declares (`CS0117`/`CS1061`) names them, says a typo is fixed in the edit, and names the one call that lands both halves when another pending edit adds the member** - `edits=[...]` for `edit_text`, `files=[...]` for `write_text`, `add=` for `replace_symbol`, `add_member` first for the rest - so an edit that uses a member another pending edit adds is no longer retried with `allowErrors=true`. Covered by `AnEditCallingAMemberNoFileDeclaresYet_NamesItAndTheOneCallThatLandsBoth` and `UndeclaredMembersTests`.
- **`get_symbol_source` given `path=` answers a member read from that file's syntax tree, realizing no compilation**, when the name (no parameter list, no generics) matches exactly one non-partial method, property, event or field declared in that file. A field report measured 452 s of compilation realization for three such reads on a 155-project solution. A type name, an overload, an explicit interface implementation, `verbose=true` and anything ambiguous still take the semantic path. Covered by `GetSymbolSource_WithItsFileOnAFreshServer_AnswersFromSyntaxWithoutRealizingACompilation` and `GetSymbolSource_WithItsFileForATypeName_StillAnswersTheSemanticOutline`.
- **Auto-discovery prefers the solution named for the host OS, and `.terse.json` can name it.** A repository root holding `xTrader.sln` and `xTrader.Mac.slnx` loaded the Mac solution on Windows (`.slnx` sorted first), silently leaving Windows-only projects out of `find_usages`, diagnostics and `build`. Candidates in one directory are now ranked host-named first, unnamed next, another OS's last (`mac`/`macos`/`osx`/`darwin`, `win`/`windows`/`win32`/`win64`, `linux` as a `.`, `-`, `_` or space separated token), whole solutions before `.slnf`. `{"workspace":{"path":"xTrader.sln"}}` or `{"workspace":{"path":{"windows":"xTrader.sln","macos":"xTrader.Mac.slnx"}}}` in a `.terse.json` overrides discovery for `terse serve`, `terse doctor` and `load_workspace` with no path, resolved against that file's directory. Covered by `Ranked_ASolutionNamedForAnotherSystem_ComesAfterTheOneTheHostCanBuild` and `DefaultAsync_ATerseJsonNamingAPathPerSystem_AnswersTheHostsEntryOverDiscovery`.
- **A guard rewrite now says what it removed in the command's own output.** The rewritten command opens with `printf '%s\n' 'terse guard: part of this command was removed and did NOT run - call instead: <call>' >&2`, so a stripped `git diff .mcp.json` no longer reads as empty output. Covered by `Prefixed_ARoutingCarryingAQuote_StaysOneSingleQuotedShellWord` and the updated `Render_ForAStrippableBatch_EmitsUpdatedInputAndNoPermissionDecision`.
- **`rename_symbol renameFile=true` and `move_type_to_file` warn when a path they moved is still staged at its old name** - `WARNING N file(s) still staged at a path this change removed from disk: ...`, which a later `git add` of the new paths carried into a commit as an `AD` entry. Only paths that became staged-but-deleted during the move are named. Covered by `Intersect_APathDeletedOnDiskAndStillStaged_IsTheOnlyOneNamed` and `Appeared_AStagedDeletionThatPredatesTheMove_IsNotNamed`.
- **`workspace_status` warns about other `terse` servers running for over a day** - `WARNING N other terse server(s) running for over a day: pid=... age=...` - one outliving its session can hold built binaries so a build no-ops. Covered by `Describe_ServersStartedOverADayAgo_AreNamedOldestFirstWithTheirAge`.
- **`load_workspace` refuses a second load that would exhaust memory with the new `ERROR InsufficientMemory`** instead of risking the server being killed mid-load (a field report lost the server loading `xTrader.sln` beside `xTrader.Mac.slnx`). The estimate is this server's resident memory per loaded project, less a 512 MB baseline, times the incoming project count; it refuses only when the estimate exceeds all available memory, never below 1 GB needed, and never when the solution file cannot be read. The remedy names `unload_workspace`, and `reload=true` loads anyway. Covered by `Describe_ASecondLargeSolutionThatWouldExhaustMemory_IsRefusedNamingWhatToUnload`.

### Fixed

- **Two concurrent writes to one file no longer lose one of them.** Each edit was computed from the snapshot its call started on and rebased onto the current solution per document, so a second write to the same file replaced the first; concurrent `rename_symbol` calls were observed dropping a change. Every call of a tool that declares `dryRun` (and is not one), plus `undo_last_change`, now runs one at a time. Covered by `TwoConcurrentWritesToOneFile_BothLand`, red before the change, and `WriteSerializerTests`.
- **`format`, `cleanup` and `gate` no longer rewrite generated code named by path, and `add_member`/`replace_symbol` insert into a generated file verbatim.** Only the changed-file default skipped `*.Designer.cs`, `*.g.cs` and the other generated suffixes; a path naming one reformatted the generator's K&R accessors to Allman, stripped blank-line indentation and dropped its `using`. A scope holding only generated files now answers `0 files changed - every document in scope is generated code, which format and cleanup never rewrite; analyze still reports on it`. Covered by `Format_NamingAGeneratedFile_LeavesItAloneAndSaysWhy` and `AddMember_IntoAGeneratedFile_KeepsTheGeneratorsBraceShapeInsteadOfReformattingIt`.
- **`gate` and `cleanup` scoped to changed lines no longer remove an unused `using` the change did not touch.** The `baseRef` narrowing applied to fixers and whitespace but not to the unused-directive sweep, so a pre-existing `using System.Text;` left the change set as an out-of-scope hunk. The other side of that trade: a `using` this task's edit made unused, on a line the task did not change, is no longer removed by a narrowed `gate` - `cleanup verify=true fix=ci` still names it. Covered by `RemoveUnusedUsings_ScopedToChangedLines_KeepsAnUnusedDirectiveOnALineTheChangeDidNotTouch`.

- **A `.terse.json` `reject` rule can no longer be bypassed by a text write.** Three paths reached disk without the policy gate: `write_text` and `edit_text` with `force=true` on a `.cs` file no loaded project compiles (a test project outside the loaded solution), `edit_text allowErrors=true` on any `.cs` file, and `write_text` with no workspace loaded. A session on a repository whose `.terse.json` sets `comments` and `xmlDocs` to `reject` with `allowOverride: false` landed 32 comment lines and an XML doc in five UI-test files that way, while the same rule refused a comment in a file of the loaded solution. Those writes are now policed from their text - the same rules, the same "only what the edit introduces counts", the configuration of the workspace root or, outside it, of the file's own directory - so a rejected rule answers `ERROR PolicyViolation` and writes nothing, a `dryRun` names it as `WARNING would be rolled back by policy`, and `allowPolicy=true` lands it with `WARNING policy overridden` unless `allowOverride` is `false`. A batch (`write_text files=`, `edit_text edits=`) is refused whole before any file lands. The remedy for a file no project compiles no longer says `nothing gates it`. Covered by `WriteText_WithForceOnACsFileNoProjectCompiles_RefusesContentThePolicyRejectsUnlessAllowPolicyIsPassed`, `EditText_WithForceOnACsFileNoProjectCompiles_RefusesAnEditThatAddsARejectedComment`, `EditText_WithAllowErrorsOnACompiledFile_StillRefusesAnEditThePolicyRejects`, `WriteAndEditBatches_OnACsFileNoProjectCompiles_RefuseAnEntryThatAddsARejectedComment`, `WriteTextAsync_ForcedOntoAFileNoProjectCompilesWhereThePolicyForbidsOverriding_RefusesTheRejectedComment` and `WriteUnboundAsync_WithNoWorkspaceWhereThePolicyForbidsOverriding_RefusesTheRejectedComment`.
- **A linked git worktree now inherits the main checkout's `.terse.json` policy.** The configuration walk stopped at the worktree's own root, so a policy kept local and untracked (`.git/info/exclude`) in the main checkout never reached any `git worktree add` checkout: there the home file decided instead. A session in such a worktree, whose main checkout rejected XML docs while the home file only warned, landed `///` blocks answered `WARNING policy  TERSE113` instead of `ERROR PolicyViolation`. A worktree's `.git` file is now followed to its common directory (`gitdir:` then `commondir`), and the main checkout's files along the same relative path join the chain below every file of the worktree itself and above the home file - for the `policy` section only, because a `workspace` path in an inherited file resolves against the main checkout and would point a worktree's server at the wrong solution; tools, build, workspace and idle settings still stop at the worktree root. A submodule's `.git` file has no `commondir` and still stops the walk. `TerseConfigFile.Chain` became `ChainAsync`, beside a new `PolicyChainAsync`. Covered by `PolicyChain_FromALinkedWorktree_CarriesTheMainCheckoutsFilesBelowItsOwnAndAboveTheHomeFile` (which also asserts the settings chain leaves the main checkout out), `PolicyChain_FromASubmoduleWhoseGitIsAFile_LeavesTheSuperprojectsFilesOut`, `WriteTextAsync_IntoALinkedWorktreeWithNoTerseJson_AppliesTheMainCheckoutsPolicy` and `WriteText_IntoALinkedWorktreeWithNoTerseJson_RefusesWhatTheMainCheckoutsPolicyRejects`.
- **`write_text stage=true` is policed too (I923).** Staged `.cs` content is checked against the policy before it reaches the git index, so a rejected rule can no longer reach a commit through the index alone; `allowPolicy=true` overrides where `allowOverride` permits. Covered by `WriteText_WithStageOfCSharpThePolicyRejects_IsRefusedAndLeavesTheIndexAlone`.
- **`edit_text` on a compiled `.cs` file no longer overrides a `reject` rule it was never asked to (new optional parameter `allowPolicy`).** The I740 compile gate passed `allowPolicy=true` on every `edit_text`, so wherever `allowOverride` was `true` (the default) a rejected rule landed as `WARNING policy overridden`. It now refuses with `ERROR PolicyViolation` like every other edit tool, and `edit_text allowPolicy=true` is the explicit override. Covered by `EditText_OnACompiledFile_RefusesAPolicyViolationUnlessAllowPolicyIsPassed`.
- **Response format: `run_tests` no longer calls a test host that ended early a timeout (I913).** A blame sequence file made every run read `this run timed out and produced no results` and `the run was stopped while these test(s) were still running`, even when the host ended after 11-47 s of a 600 s budget, long before the hang collector (15 s below the budget) could fire. A run that ended before its hang window now answers `WARNING the test host exited early (exitCode=N, elapsedMs=M), before any deadline - this is not a timeout - while these test(s) were still running: ...`, plus `incomplete project(s): ...`, VSTest's own `reason: ...` when it printed one, and a remedy to run each named test alone. A real hang or deadline keeps the old wording. Covered by `Early_AHostThatEndedLongBeforeItsHangWindow_IsNotATimeout`, `Early_ARunThatReachedTheHangWindow_StaysAHang` and `Render_ForAnEarlyExit_NamesExitCodeElapsedRunningTestsAndReasonAndNeverSaysTimedOut`.
- **`rerun_failed` after a `run_tests` whose build failed replays that run instead of answering `no failing test is remembered` (I927).** A run whose build failed now leaves its target, filter, projects and scope in memory, and `rerun_failed` replays them, ending with `NOTE no failure is remembered - the last run_tests in this workspace failed to build, so its whole selection was replayed instead`. Failures still outstanding win over the replay, a later green run forgets it, and `tests=`/`exclude=` or `noBuild=true` beside a replay are refused naming why - `noBuild` would replay the binary from before the failed build. Covered by `Remember_ARunWhoseBuildFailed_IsReplayableWithItsFilterAndTargets`, `Remember_AGreenRunAfterAnUnbuiltOne_ForgetsTheReplay`, `Remember_AnUnbuiltRunAfterRememberedFailures_KeepsTheFailuresInsteadOfAReplay` and `Request_FromAnUnbuiltMemory_ReplaysItsTargetFilterAndTargetsUnderTheRememberedScope`.
- **The detached `run_tests` E2E test builds its own copy of `SelectionSolution` (I922).** `RunTests_Detached_AnswersAnIdAtOnce_AndStatusReturnsTheFinishedVerdict` built `fixtures/SelectionSolution` in place while its class sits outside the serializing collection, so a concurrent build or clean of that fixture by another class could turn it into `FAILED exitCode=1 ... no test results`. It now copies the fixture without `bin`/`obj` to a gitignored `artifacts/e2e-selection-<guid>`, runs there and deletes it. Test-only.
- **`edit_text` no longer matches a dedented anchor whose first line is the tail of a longer identifier (I917).** `enabled: true\nbar: 1` matched inside `  foo_enabled: true\n  bar: 1` and rewrote a key the caller never named. A head starting with a letter, digit or `_` is now refused when the character before it is one too; a head after whitespace or punctuation still matches mid-line. Covered by `Find_ForADedentedAnchorWhoseFirstLineIsTheTailOfALongerIdentifier_StaysUnmatched`, `Find_ForAMidLineHeadNotGluedToALongerIdentifier_StillMatchesMidLine` and `EditText_ForADedentedAnchorWhoseFirstLineIsTheTailOfALongerKey_RewritesNothing`.
- **`write_text` holds the `force=` and `overwrite=` a write was sent with in its `retryWith` token (I911)** - the top-level flag and each `files=` entry's own `force` - so replaying a rolled-back or previewed forced batch of new `.cs` files needs only the token. A corrected `path=` on a one-file replay inherits neither: it asks for force and overwrite again (`Overwrite_ReplayedOntoACorrectedPath_IsNotInheritedFromTheToken`). Covered by `WriteText_AForcedBatchRolledBack_ReplaysFromItsTokenWithoutForce`, `WriteText_AForcedBatchDryRunThatWouldLand_AppliesFromItsTokenWithoutForce`, `WriteText_AForcedSingleFileDryRunThatWouldLand_AppliesFromItsTokenWithoutForce` and `Carried_ForAWriteWithForceAndOverwrite_HoldsBothBesideTheContent`.
- **A multi-file `add_member typeSymbolIds=` / `replace_symbol symbolIds=` batch no longer adds a `usings=` entry to every file when the one file that uses it already imports it (I912).** That file now counts as where it is needed, and a skipped entry ends the answer with `NOTE usings= skipped in files that do not use them: <namespace> in <N> file(s)`. An entry no file uses or imports still lands everywhere. Covered by `AddMember_WithTypeSymbolIdsAndAUsingOneFileAlreadyImports_LandsItInNoOtherFileAndNamesTheSkip`.
- **The guard judges a brace list by its expansions when it looks for .NET source (I918).** `cat {/tmp/a,/other/x.cs}` was allowed because the source check read the extension `.cs}`; the Glob `pattern` and Grep `glob` now deny `**/*.{cs,razor}` like `**/*.cs`. Covered by `Guard_ForABraceListOneOfWhoseAlternativesIsDotNetSourceOutsideTheTree_DeniesItAsSource` and `Inspect_ForABuiltInWhoseBraceGlobListsDotNetSource_Denies`.
- **A text read of a bare `$VAR` is judged like an unassigned path (I915).** `printf -v f README.md; cat "$f"`, `read f; cat "$f"` and `. script.sh; cat "$f"` were allowed because a lone `"$f"` is not path-shaped. A `$NAME` or `${NAME}` operand no literal binds now counts as inside the tree; a literal binding is still judged by that literal, so `LOG=build.log; tail -5 "$LOG"` is denied like `tail -5 build.log` (moved from `Inspect_ForAVariableHoldingNoDotNetSource_KeepsTheVerdictTheUnexpandedCommandHad` to `Guard_ForATextReadOfAVariableBoundToALiteralInsideTheTree_DeniesItLikeItsLiteral`). Accepted false positive: `head -n "$N" file` with `N` never assigned. Covered by `Guard_ForATextReadOfABareVariableNoLiteralBinds_DeniesItNamingTheVariable`.
- **A loop over a variable the same command assigned a literal path is judged by that path (I916, I921).** `L=/tmp/ci; for f in "$L/a.log" "$L/b.log"; do tail -5 "$f"; done` and the same shape beside a background `& B=$!` were denied as `'$L/a.log' is not assigned`. A literal assigned once before the loop, with no `source`, `.` or `eval`, is now filled before the loop is unrolled, and a remaining denial names the literal. A statement after `cd <dir> &&` into a directory that does not exist is still judged at the starting directory. Covered by `Guard_ForALoopOverAVariableAssignedALiteralOutsideTheTreeBeforeIt_AllowsTheRead`, `Guard_ForALoopOverAVariableReassignedSourcedOrLandingInTheTree_StillDeniesTheRead`, `Guard_ForALoopOverAScratchVariableTheCommandAssignsBesideABackgroundJob_AllowsItInsteadOfCallingItUnassigned` and `Guard_ForAStatementAfterACdIntoADirectoryThatDoesNotExist_StillJudgesItInTheTree`.

## [0.84.1] - 2026-11-13

### Fixed

- **A long-running server no longer keeps every workspace a reload replaced (I919).** Since 0.81.0 the I853 write ledger stored each call's read mark in an `AsyncLocal` that referenced the `LoadedWorkspace`, and overlapped I/O started inside a call and still pending after it - the build-host pipe a reload or an add-file edit opens - captures that `ExecutionContext`, so every reload pinned the workspace it replaced, with its whole Roslyn solution and compilations, for the life of the process. A heap dump of a 0.83.0 server at 11 GB held 36 `LoadedWorkspace` and 1 945 `CSharpCompilation` objects while its registry held one, each rooted `strong handle -> ThreadPoolBoundHandleOverlapped -> ExecutionContext -> WriteLedger+ReadMark -> LoadedWorkspace`; another server reached 24.7 GB. Over 8 add-file-then-reload cycles on the fixture, 0.83.0 kept 9 workspaces and 17 compilations alive after a forced collection, this build 1 and 1. The mark now references the workspace's own write ledger, which holds a few path stamps, so a captured context no longer roots a solution; the overtaken-write check is unchanged because each workspace owns exactly one ledger. Covered by `ReloadAsync_WhileAContextCapturedDuringACallIsStillAlive_LetsTheReplacedWorkspaceBeCollected`, which fails on the old ledger and passes on the new, with a control case that captures no mark.

## [0.84.0] - 2026-11-13

### Added

- **`analyze` scores CodeScene's two history biomarkers under `TERSE114` (I895): developer congestion (more than 3 authors in the last 200 commits) and change coupling (another C# file changed in at least 3 and at least half of a file's commits).** Each is its own `HEURISTIC` line, `<file> - developer congestion HEURISTIC: N authors in the last 200 commits exceeds 3` / `<file> - change coupling HEURISTIC: co-changed with <path> in N of its M commits reaches 50%`, at position 1:1. One `git log` per workspace, cached against HEAD; the edit gate and `gate` never read history, so edits pay no process spawn. Covered by `HistoryHealthTests` and `HistoryHealthE2ETests`.

### Changed

- **TerseSharp targets .NET 11 and needs the .NET 11 runtime** (`net11.0`, `global.json` pins SDK `11.0.100`). 0.83.0 already rolled forward onto the .NET 11 runtime wherever one was installed (`RollForward=latestMajor`), so what SDK 11 users were missing is the compiler, below. Forced onto the .NET 10 runtime, a server cannot host SDK 11's MSBuild and silently evaluates an SDK 11 solution with an older SDK (observed: 10.0.400 instead of 11.0.100, one document fewer). A solution pinned to the .NET 10 SDK still loads. A machine with only the .NET 10 runtime can no longer run the tool: install the .NET 11 runtime, or stay on 0.83.x. `terse doctor`'s `server runtime` check now requires 11.
- **Roslyn moves to `5.12.0-1.26529.118`, the exact compiler SDK 11.0.100 ships**, so `doctor` reads `roslyn: terse carries 5.12.0.0, the selected SDK carries 5.12.0.0` and SDK 11's Razor source generator and code-style fixers load inside the server again. nuget.org carries no 5.12 yet, so a source-mapped `nuget.config` takes `Microsoft.CodeAnalysis.*` from Microsoft's `dotnet-tools` feed as well; every other package still resolves from nuget.org only. Because `dotnet tool install --add-source` refuses to run under a source-mapped config, the CI and release steps that install the freshly packed tool now run outside the repository with an absolute source and `--version` pinned to the packed version, and assert `terse --version` reports it - before, a mapping-free install could have passed with the 0.83.0 already on nuget.org. The README's build-from-source line says the same. Roslyn 5.12 needs MSBuild 18, so the compile-only `Microsoft.Build` references move to 18.12.2 (SDK 11's own MSBuild) with `Microsoft.NET.StringTools` beside them; `Microsoft.Extensions.Hosting` and `System.Management` move to 11.0.0.
- **Every fixture solution targets `net11.0` and pins SDK `11.0.100`**, so CI installs one SDK. `FixtureSdkPinTests` asserts the new pin. `OrderBook.bySymbol` in `FixtureSolution` takes the C# 15 `[with(StringComparer.Ordinal)]` form, because SDK 11's IDE0028 started flagging the old spelling and grew the widest `gate` answer past its 900-token budget by exactly that one finding; `StyleSample` stays the fixture's one deliberate IDE0028 sample.
- **Source adopts C# 15 collection expression arguments** - `[with(comparer)]`, `[with(capacity)]`, `[with(comparer), "item"]` - in 37 files: SDK 11's code-style fixer rewrites `new(comparer)` and `new(count)` that way and the ubuntu `dotnet format style` step fails on the old spelling. This closes the language half of `I428`.
- **.NET 11's `TextWriter.WriteLineAsync(string, CancellationToken)` is used everywhere CA2016 now asks for it.** Normal output forwards the call's token; the failure reports written inside a `catch` pass `CancellationToken.None`, so a crash report still reaches stderr while the process shuts down. CA1860, CA1877 and CA2026 findings the .NET 11 analyzers added are fixed the same way.
- **Measured against the 0.83.0 .NET 10 build** (5 cold one-shot runs each, median, on this repository at 0.83.0 under SDK 10.0.301, every answer byte-identical): process start falls from 139 ms to 93 ms; the semantic calls themselves run 1-4% faster (`analyze` 10.0 s to 9.7 s, `get_file_outline` 3.05 s to 2.94 s, `search_symbols` 3.49 s to 3.37 s, `find_usages` 4.76 s to 4.71 s), inside their run-to-run spread; workspace load is 3% slower (4.33 s to 4.47 s), which the .NET 10 build rolled forward onto the .NET 11 runtime does not show, so it comes from Roslyn 5.12; peak memory is up to 6% higher (mean +2.7%, of which the runtime alone accounts for +1.7%). End to end a cold call costs the same.
- **Tests:** `ObservedSiblingSpellings_BindToTheirCanonicalParameter_InsteadOfAnsweringInvalidArgument` warms the workspace before it compares two answers byte for byte - run first on a cold server, as the .NET 11 test order put it on ubuntu and windows, the first answer carried the one-off `compilations=realized` note. The shared-fixture census now prints the fixture's `git diff` (first 4 000 characters) beside the dirty paths, so a red leg names what was left behind. It named `StyleSample.cs` holding a gate result on macOS: the robustness sweeps call every tool with empty arguments on the shared server, and `undo_last_change` with an empty `workspace` really undoes - on macOS it reverted the previous test's restore, where the watcher had not yet dropped the snapshot. Both empty-argument sweeps now reload the workspace first, as the no-argument sweep already did, and `NoSweepEverWritesOutsideTheWorkspaceOrTouchesTheSolution` leaves undo history the way an earlier test does and asserts the sweep did not revert it; the gate tests now verify their own restore landed.
- **Tool descriptions: the `targetFramework` parameter descriptions of `build`, `run_tests`, `list_tests`, `project_create` and `load_workspace` give `net11.0` as their example** instead of `net10.0`.
- **.NET 11's two new child-process switches were tried on every child the server spawns (`dotnet build`, `dotnet test`, `git`) and both withdrawn; `ChildProcess.StartInfo` is unchanged.** `KillOnParentExit` (a Windows job object, Linux `PR_SET_PDEATHSIG`) would stop a crashed server's `dotnet test` from keeping its test host, locked `bin/` outputs and memory; with it, the windows CI leg went red in 2 of 2 runs on `TestingPlatformE2ETests.RunTests_OnATestingPlatformSolutionWithATestSelector_RunsOnlyThatClass` - `dotnet test`'s output stayed open past the 2 s drain grace, so `run_tests` answered the full report instead of its one line - a test that had passed every windows run since August. `StartInfo_LeavesTheChildLifetimeToTheRuntime` keeps it unset. `InheritedHandles = []` was withdrawn first: with it, an add-document edit (`write_text` of a new `.cs` file, `rename_symbol renameFile=true`) answered `ERROR Transient: RemoteInvocationException` from MSBuild's BuildHost on every full E2E run (4 of 4, the windows CI leg included, where the interrupted rename left `TwinCharlie.cs` behind and cascaded ~40 failures), and on none of the 2 runs without it. The mechanism is not known; `StartInfo_LeavesHandleInheritanceToTheRuntime` keeps the list unset.
- **.NET 11 span whitespace scans replace hand-written ones**: `SnippetSearch.Depth` (now the shared indentation width), `SnippetSearch.Lead`, `MemberDeclaration.Moved`, `TextCompressor.CommonIndent` and `FileService.Token` use `IndexOfAnyExceptWhiteSpace` / `IndexOfAnyWhiteSpace` / `LastIndexOfAnyWhiteSpace`, and `MemberDeclaration.Dedented`, `MemberDeclaration.ParseAll` and the three `ToolGuard` pipeline filters ask `IsWhiteSpace` of a span instead of allocating a trimmed string. BenchmarkDotNet on .NET 11, old against new: `CommonIndent` over the 3 700-line `ToolGuard.cs` 49.1 to 37.5 us, the indent width of every line of it 47.3 to 36.9 us, `Dedented` on a 30-line declaration 542 to 4.7 ns and 3 280 B to 0, `Token` 77 to 21 ns, the `ParseAll` loop guard 183 to 3.5 ns and 2 328 B to 0, the guard's pipeline filter 68 to 41 ns and 200 to 48 B. `Depth_TreatsExactlyTheCharactersCharIsWhiteSpaceAccepts_AsIndentation` pins that the new scans use exactly `char.IsWhiteSpace`'s set over all 65 536 chars, which the replaced `Trim` calls used.
- **`DetachedRuns` waits with `Task.WaitAsync` instead of racing `Task.Delay` through `Task.WhenAny`** - one call instead of a linked token source, a raced delay and an explicit cancel, which is the shape CA2027 asks for - and the lock-holder report probes a pid with .NET 11's `Process.TryGetProcessById` instead of catching `ArgumentException`. `src/BannedSymbols.txt` now bans `Task.WhenAny(Task, Task)` and `Process.GetProcessById`, and `BannedApiTests` pins both.
- **Every project under `src/` compiles with .NET 11 runtime async (`<Features>$(Features);runtime-async=on</Features>` in `src/Directory.Build.props`)**: the runtime, not the compiler, now drives every `async` method. It removed every compiler-generated async state machine (`terse.dll` 388 to 0, `TerseSharp.Core` 927 to 67, the rest iterators), 21-22% of the two assemblies' IL and 9-10% of the shipped win-x64 ReadyToRun images (`terse.dll` 2.80 to 2.54 MB, `TerseSharp.Core.dll` 4.94 to 4.49 MB). crossgen2 precompiles the runtime-async methods: on a cold ReadyToRun `get_file_outline`, `DOTNET_JitDisasmSummary=1` lists 168 TerseSharp methods JIT-compiled against 621 before, one of them async against 411 (each classic state machine needed its own `AsyncMethodBuilderCore.Start<d__N>` instantiation at run time), and 15 209 methods in all against 16 039. The RID package starts in 107 ms against 109 ms (392 ms with ReadyToRun disabled) and that call takes 5 144 against 5 300 ms, byte-identical. A long-running `serve` took 7.5% longer per iteration of ten tools (2 294 against 2 133 ms, median of 3 rounds x 20 iterations on this repository), inside the 10% gap the same benchmark measured between two builds that differ in no measured path (2 356 against 2 133 ms), and held 8.5% more working set (2 338 against 2 154 MB), and the plain-JIT cold one-shot calls stayed inside their run-to-run spread. The same benchmark found the process-start and whitespace changes above neutral at whole-call scale, inside the spread, with memory unchanged (2 154 against 2 123 MB).
- **Response format: a `.cs` refusal no longer steers to a call that cannot work (I906).** A new file's remedy says "create it with write_text force=true" instead of `call write_text(path, content, force=true)`, and the single-file `write_text` note says the retry is `retryWith=<the token below>` plus the one flag the remedy names - `content=` again re-sends the whole file. An existing `.cs` no loaded project compiles answers `'<path>' is a C# file no loaded project compiles` with `force=true` or a `load_workspace` of the solution that compiles it, instead of naming symbol tools that cannot address it. Pinned by `EditText_OnACsFileNoProjectCompiles_IsStillRefusedWithoutForce` and `WriteText_ANewCsFileRefusedForWantOfForce_IsReplayedByTheTokenPlusForceAlone`.
- **Response format: a `write_text files=` batch with a refused entry opens with `<written> of <total> written - <k> refused` (I884)**, so an `ERROR EditConflict` for a file another call overtook is no longer buried under a success line. A batch with nothing refused is unchanged. Pinned by `Tallied_ABatchWithARefusedEntry_OpensWithHowManyWereWrittenAndRefused`.
- **Tests: every E2E that creates a file through `write_text` retries a `Transient` from a clean slate (I891).** `TransientWrites.WriteNewAsync` takes `files=` batches and deletes every created path before the retry, and the tests that still created through the blind `WriteAsync` move to it. Answering the landed file's gate verdict inside the server was rejected: after the build host drops the call, whether the in-memory solution holds the added document is unknown, so that verdict could not be proven.

### Fixed

- **A `run_tests changed=true` that queued behind a build or test run selects its test projects from the tree as it is when it enters, not as it was when it was queued (I886).** Only the `noBuild=true` stale-binary note was recomputed after the wait. Covered by `SpawnedAsync_WhenItQueuedBehindAnInFlightRun_RunsOnTheTargetReselectedAfterEntering` and `SpawnedAsync_WhenNothingIsInFlight_NeverReselectsTheTarget`.
- **Tests: the two review fixes of the 0.82.0 round now have regression tests (I888):** `SpawnedAsync_WhenItQueuedBehindAnInFlightRun_RunsTheActionOnlyOnceItHoldsTheSolution` pins that a queued call does its work - including the `noBuild=true` staleness check - only once it holds the solution, and `Analyze_WithAPathAndElevenPaths_ReservesASlotForThePathAndNamesTheLastTwoInNext` pins `PARTIAL 10 of 12` when `path=` takes one of the ten slots.
- **Response format: `analyze` with `baseRef=` or `changed=true` reports the policy rules that are on with no `.terse.json` (`TERSE112 comments`, `TERSE113 xmlDocs`) on the lines this tree added or changed (I893).** An edit warned about a comment that a later `analyze changed=true` of the same file called clean, because `analyze` read the loaded policy instead of the effective one. A plain `analyze path=` still stays silent about the ambient rules, so a codebase that uses comments is not flooded; `gate` is unchanged. Covered by `Analyze_WithNoCheckedInPolicyAndABaseRef_ReportsTheAmbientCommentRuleOnTheLinesThisTreeAdded` and the unchanged `Analyze_WithNoCheckedInPolicy_StaysSilentAboutTheAmbientCommentRule`.
- **`analyze` cut short by `timeoutSeconds` no longer reports policy findings from the projects its `PARTIAL` trailer names as not analyzed, and `terse call` steers a misspelled parameter whose string value reads `[...]` to an array parameter, as the stdio server already did (I887).** Covered by `Scanned_ForAScopedPassWithAnUnfinishedProject_KeepsOnlyTheFinishedProjectsDocuments` and `Call_WithAMisspelledParameterWhoseStringReadsAsAnArray_IsSteeredToTheArrayParameterExactlyAsTheServerWould`.
- **An array parameter sent as a JSON string is bound as the array it holds (I878).** `get_type_outline symbols="[\"T:Ns.Type\"]"` - by its declared name or an alias - answers exactly as `symbolIds=["T:Ns.Type"]` does, instead of an unattributed `JsonException ... Path: $`; a string that is not a JSON array answers `<tool> rejected the call: symbolIds was sent as a string - pass a JSON array`. Pinned by `GetTypeOutline_WithAnArrayParameterSentAsAStringHoldingAnArray_AnswersAsIfTheArrayWasSent` and `GetTypeOutline_WithAnArrayParameterSentAsAStringThatIsNoArray_NamesTheParameterAndAsksForAJsonArray`.
- **`run_tests tests=[...]` blames the build, not the name, when a project failed to build (I876).** An entry that ran 0 tests in a run where `<project>` did not build now says `ran 0 tests - not run if it is in <project>, which did not build; fix the build before checking the name`; a run where every project built keeps the old line. Pinned by `RenderTest_ForAnEntryThatRanNothingWhileAProjectFailedToBuild_BlamesTheBuildNotTheName`.
- **`TERSE_FOLDER_RULES=0` also drops the `PostToolBatch` hook (I881).** Since I866 `terse guard --post-batch` only lifts the folder-rules hold, so with folder rules off it started a process per batch to do nothing. `terse install --guard` no longer registers it then, and the asset refresh `terse serve` runs at startup removes it from an existing install - and restores it once the variable is unset. Another tool's `PostToolBatch` hook is kept. Pinned by `Guarded_WithFolderRulesOff_DropsTheFolderRulesHooksKeepsTheGuardAndStaysCurrent` and `Guarded_WithFolderRulesOff_KeepsAnotherToolsPostToolBatchHook`.
- **The guard names an assigned variable's resolved path when it still denies a read (I904).** `S=<scratch>; cd "$S/warm" && cat "$S/warm/out.txt"` - where `warm/` holds a project - was denied with "'$S/warm/out.txt' is not assigned in this command" and routed to `read_text path="$S/warm/out.txt"`, which no call can take. The read is denied because the `cd` enters that project's tree; the reason and the `Call this instead` line now name the resolved path. Pinned by `Inspect_ForAReadAfterACdIntoAnotherDotNetTreeThroughAnAssignedVariable_NamesTheResolvedPathInsteadOfCallingItUnassigned`.
- **`find <a path outside the tree> -name "*.trx"` is no longer denied (I902).** The value of `-name`, `-iname`, `-path`, `-ipath`, `-wholename`, `-iwholename`, `-regex`, `-iregex`, `-lname` and `-ilname` is a pattern, not a path operand. `-newer`'s file still counts, and `-name "*.cs"` is still .NET source. Pinned by `Inspect_ForAFindOutsideTheTreeWhosePatternLooksLikeAFile_AllowsItBecauseThePatternIsNotAPath` and `Inspect_ForAFindWhoseRootOrComparedFileIsInTheTreeOrWhosePatternNamesSource_StillDeniesIt`.
- **A `for` loop over a path held in an exported variable such as `$TEMP` is judged like its literal spelling (I903).** `for f in "$TEMP/ci-ubuntu.log"; do grep -n FAIL "$f"; done` was denied as "not assigned" while `grep -n FAIL "$TEMP/ci-ubuntu.log"` was allowed. The unroller now fills exported variables first, and refuses to when the command binds the name itself - `NAME=`, `NAME+=`, `read NAME`, `printf -v NAME`, or a sourced file. Pinned by `Inspect_ForALoopOverAPathAnExportedVariableHoldsOutsideTheTree_AllowsTheReadLikeItsLiteralSpelling` and `Inspect_ForALoopOverAnExportedVariableThatNamesSourceIsReassignedOrAlsoWalksTheTree_StillDeniesIt`.
- **The guard judges every word of a `for` loop, not only their join (I910).** `for f in "<outside>/notes.md" src/notes.md; do cat "$f"; done` was allowed because the joined word list read as one path outside the tree, so the in-tree second word was never judged; the reversed order was denied. A loop too long or too nested to judge word by word now has its words judged as separate operands instead of one joined path. Pinned by `Inspect_ForALoopWhoseLaterWordNamesTheTree_DeniesItThoughItsFirstWordIsOutside`.
- **`load_workspace` and `workspace_status` warn when the SDK's Roslyn is newer than the one terse carries (I900)**, with `WARNING roslyn=<carried> < sdk=<sdk> - ...`; until now only `doctor` and `workspace_status verbose=true` named the gap while every gated edit counted C# 15 syntax as errors. **`cleanup verify=true` is refused with the new `ERROR ToolchainMismatch`** under that gap instead of answering `clean`. Covered by `DoctorRoslynGapTests` and `OnAToolchainWhoseSdkRoslynMatches_StatusCarriesNoGapAndCleanupVerifyStillAnswers`.
- **`diff_symbols` names a hunk inside a field initializer as `EXACT F:<id>` (I901)** instead of `HEURISTIC  the declaration has no symbol`: a field or event-field declaration resolves through the variable declarator the hunk sits in. A hunk spanning several declarators of one field stays HEURISTIC. Covered by `DiffSymbols_ForAHunkInsideAFieldInitializer_NamesTheFieldAsAnExactId`.
- **`search_regex` anchors `$` at the end of every line of a CRLF file (I889).** `^### Fixed$` over a CRLF `CHANGELOG.md` answered 0 matches, a false proof of absence. A pattern containing `$` now compiles on the backtracking engine with .NET 11's `RegexOptions.AnyNewLine` (the NonBacktracking engine refuses that option); every other pattern keeps the linear engine. Covered by `SearchRegex_OverACrlfFile_AnchorsDollarAtTheEndOfEachLineOnBothEngines` and `AnyNewLine_AnchorsDollarBeforeACarriageReturnOnTheBacktrackingEngineOnly`.
- **`changed_files` says why a repeat was not replayed as `UNCHANGED` (I890).** A re-run of the same listing ends with `NOTE re-ran: stamp moved <component> <before>-><after>` (`generations`, `events`, `stirred`, `index`, `HEAD`, `packed-refs` or `ref`), or `NOTE re-ran: no stamp watch=<state> gaps=<n> pending=<n>` when no stamp could be taken, the shape `build` and `run_tests` already print. Covered by `Remember_AfterAListingUnderADifferentStamp_NamesTheComponentThatMoved`, `Remember_WithNoStamp_NamesWhyTheStampWasUnavailableAndNeverReplays`, `Remember_UnderTheSameStamp_AddsNoNote` and `ChangedFiles_InALinkedWorktreeRepeatedAfterAWrite_NamesWhyItReRan`.
- **Response format: a missing pinned SDK answers `ERROR SdkNotFound` instead of `ERROR Transient` (I897).** When hostfxr's "A compatible .NET SDK was not found" is anywhere in the failure chain, the answer names the requested version, the `global.json` path and the installed SDKs from hostfxr's own message, and the remedy says a retry cannot succeed. Covered by `Boundary_ABuildHostFailureCarryingHostfxrsMessage_AnswersSdkNotFoundInsteadOfTransient` and `MissingSdk_ForHostfxrsMessageInsideABuildHostFailure_NamesTheRequestedVersionTheGlobalJsonAndTheInstalledSdks`.
- **Response format: a `delete_symbol` dry run withholds the deleted text (I872).** It answers the compile verdict (`errors=`, a would-be rollback and its errors, unchanged) and one `<path>  changedLines=N` line per file under `dryRun - the deleted text is withheld; verbose=true shows the diff`; `verbose=true` restores the full diff. This is the one scoped exception to "a dryRun is never condensed": the deleted text is source the caller already addressed. Covered by `DeleteSymbol_DryRunOfAWholeType_AnswersOneLinePerFileWithoutTheDeletedTextUnlessVerbose`, `DeleteSymbol_DryRunThatWouldBreakTheBuild_StillNamesTheErrorsWithoutTheDeletedText` and `DeleteSymbolDryRun_OnTheWidestType_StaysUnderItsBudget`.
- **`package_list outdated=true` answers when `dotnet list package --outdated` fails (I896).** On this repository, under SDK 10.0.301 and SDK 11 alike, the CLI exits 1 with `Sequence contains no matching element` on a central-package-management project, and the tool answered `FAILED ... nothing was examined`. It now looks every declared reference up in the nuget.org flat container (`/v3-flatcontainer/<id>/index.json`): the project's own `PackageReference`s, those its `Directory.Build.props` chain adds and central `GlobalPackageReference`s, each version resolved through `VersionOverride`, `Version` or `Directory.Packages.props`. Each outdated reference is a `HEURISTIC  <id>  <current> -> <newest>` line and each one it could not look up is `UNRESOLVED  <id>  <version>  <reason>`; a prerelease is offered only for a prerelease pin. The note still names the CLI failure and says transitive packages and other feeds were not examined. `vulnerable=true` is unchanged. Covered by `FlatContainerTests` and `PinsAsync_ResolvesEveryDeclaredReferenceToItsOverriddenOrCentralVersion`.
- **`mine-sessions` no longer counts a replayed tool call twice (I908)**: correction 10 of the M2 script skips `api-request`/`api-request-blob` records, drops any `tool_use` id already counted, prints the skipped count, and asserts no id is counted twice.
- **`search_symbols path=` takes a directory or a project (I907):** a directory under the root, a project name such as `TerseSharp.Core`, or a project file keeps only the declarations under it, tagged `scope path=<dir>`, and never falls back to the solution or to referenced assemblies. A value matching none of those still answers DocumentNotFound, whose remedy now names the closest project. Covered by `SearchSymbols_WithADirectoryPath_KeepsOnlyTheDeclarationsUnderItAndNeverFallsBackToMetadata` and `SearchSymbols_WithAProjectNamePath_ScopesToThatProjectAndAnUnknownOneNamesTheClosestProject`.
- **`get_type_outline symbolIds=` past 20 no longer drops the rest silently (I879):** it answers the first 20, then `PARTIAL 20 of N symbolIds answered` and a `next:` call naming the rest. Covered by `GetTypeOutline_WithMoreThanTwentySymbolIds_NamesTheRestInAPartialNextCall`.
- **New optional parameters: `find_usages scope=src|test`, `get_type_outline inherited=true`, `list_tests filter=` (I880).** `find_usages` keeps one half of the solution and names how many usages it hid (refused beside `impact=true`); `get_type_outline inherited=true` outlines every base class up to `System.Object` under `inherited from <id>`; `list_tests filter=FullyQualifiedName~X` is read as `contains=X` and any other filter expression is refused naming `contains=`. `get_file_outline verbose=true` is still refused, now with a steer to `read_text verbose=true`, and six same-meaning spellings bind to their canonical parameter: `search_regex onlyMatching`, `read_text range`, `add_member typeId`, `find_files patterns`, `edit_text old`/`new`. `tools/list` grows from 30 874 to 31 064 tokens and `ToolCensus.AdvertisedSurfaceBudget` moves to 31 100. Covered by `FindUsages_WithScope_KeepsOneHalfAndCountsWhatItHid`, `GetTypeOutline_WithInherited_OutlinesEveryBaseClassButObject`, `GetFileOutline_WithVerbose_IsRefusedWithASteerToReadText`, `SameMeaningSpellings_BindToTheirCanonicalParameter` and `FilterAsContains_ReadsAFullyQualifiedNameContainsFilterAsContains`.
- **Response format: batched reads count only what they answered (I885).** `xaml_validate paths=` and `get_file_outline paths=` (with or without `ref=`) summarise answered/total files, so a NOT_FOUND entry or a failed `git show` reads `1/2 files` instead of `2 files`; `read_text` no longer says `PARTIAL 10 of N paths answered` when its shared `maxChars` budget stopped earlier. Covered by `BatchedReads_CountOnlyTheEntriesTheyAnswered` and `ReadText_WhenTheBudgetAndTheSpillBothFire_NeverClaimsMoreThanItRendered`.
- **Response format: an `edit_text edits=[...]` entry whose file name another entry shares answers its workspace-relative path (I898)**, so thirteen `Directory.Build.props` lines read as thirteen files; unique names keep the bare name. Covered by `EditText_WithEntriesNamingFilesThatShareAName_PrintsEachSharedNameAsItsRelativePath`.
- **`edit_text` matches a multi-line oldText whose first line, or whole block, sits deeper than the file (I875)** when its other lines share one shift; the first line lands at the file's own column and newText's other lines move by the same shift. Lines that drift to different depths are still refused, and the first line must sit on its own after indentation, never inside a longer identifier. Covered by `Find_ForAnAnchorWhoseFirstLineIsASuffixOfALongerIdentifier_IsNotMatchedByTheShiftedStage`, `Find_ForAnAnchorWhoseFirstLineSitsDeeperThanTheFile_MatchesTheRestAtTheirCommonShift` and `EditText_ForAnchorsDeeperThanTheFileOrWithADeeperFirstLine_AppliesEachReindentedByItsOwnShift`.
- **`replace_symbol retryWith=rN append=true` keeps a held `add=` on the held members' type (I873).** When the token's `add=` had no `addTo=` and the appended `symbolIds=` belong to another type, the helpers land beside the held members instead of refusing `these targets do not share one`; the resolved type is held as `addTo=` on any token the call issues. Covered by `ReplaceSymbol_AppendingATargetOfAnotherType_KeepsTheHeldAddOnTheHeldContainer`.
- **Response format: a `replace_symbol` or `add_member` dry run that would be rolled back holds its batch under a `retryWith` token (I874)**, closing with a note and `retryWith=rN` (never `applies this preview`, because replaying the token alone would be rolled back too). `replace_symbol retryWith=rN append=true` with the callers the errors name lands the previewed batch and its callers in one edit. Covered by `ReplaceSymbol_ADryRunThatWouldBeRolledBack_HoldsItSoAppendLandsItWithItsCallers` and `AddMember_ADryRunThatWouldBeRolledBack_HoldsItSoReplaceSymbolAppendLandsIt`.
- **Response format: an `add_member` refused because `before=`/`after=` names no member of a type holds its token WITHOUT that placement (I892)**, and the note says so: `retryWith=rN` alone appends the members at the end of each type. Covered by `AddMember_ABatchRefusedForAnAnchorOneTypeLacks_HoldsItWithoutThePlacementSoTheTokenAloneLands`.
- **Response format: a guard denial names the schema load beside the call (I909).** The hook's `Call this instead: <call>` now ends `  - if its schema is not loaded: ToolSearch select:mcp__terse-sharp__<tool>[,...]`, one entry per tool the routing calls, and `SKILL.md` opens its tool table with one `ToolSearch select:` string for the 15 most-loaded tools. Covered by `Render_ForADenial_NamesTheToolSearchLoadOfEveryToolItRoutesTo`, `Render_ForARoutingThatQuotesTheWordThen_LoadsOnlyTheToolItCalls` and `Render_ForADenialWithAReissuedRemainder_LoadsNoToolFromTheShellText`.
- **Response format: a denied compound re-issues each segment as the command spelled it, and a shell loop as one segment (I877).** `X=1; dotnet build; echo $X` re-issued `echo 1`; it now re-issues `echo $X`, while the reason still names the resolved path. A `for`/`while`/`until`/`if`/`select` block re-issues as ONE segment when nothing in it is denied, and not at all when it holds a denied segment. Covered by `Guard_ForADeniedChainAfterAnAssignment_ReissuesTheRemainderAsTheCommandSpelledIt`, `Guard_ForADeniedSegmentInsideALoop_ReissuesNoFragmentOfTheLoop` and `Guard_ForAnAllowedLoopBesideADeniedSegment_ReissuesTheWholeLoopAsOneSegment`.
- **The guard keeps denying a loop whose variable is rebound by an attached flag or a sourced file (I882).** `printf -vr`, `read -ar`, `.`/`source` and `eval` now count as a rebind, so `for r in /tmp/a; do printf -vr src; find "$r"; done` no longer runs `find src`. Covered by `Guard_ForALoopThatRebindsItsVariableThroughAnAttachedFlagOrASourcedFile_StillDeniesTheRead` and `Guard_ForALoopWhoseVariableNoFlagOrSourcedFileRebinds_StillAllowsTheRead`.
- **The guard judges a brace list by every path it expands to, and collapses `..` in a POSIX path on Windows (I883).** `cat /tmp/{x,../repo/README.md}` read an in-tree file unguarded, bare or in a loop. Each alternative of a `{a,b}` operand is now judged - including a word that is the whole list, whose outer braces the tokenizer strips - up to 32, past which the operand counts as inside the tree. Covered by `Guard_ForABraceListOneOfWhoseAlternativesLandsInTheTree_DeniesTheRead`, `Guard_ForABraceListWhoseEveryAlternativeLiesOutsideTheTree_AllowsTheRead` and `Guard_ForAPosixPathThatClimbsOutOfTmpBackIntoTheTree_JudgesItInsideTheTree`.

## [0.83.0] - 2026-11-08

### Added

- **`TERSE114 codeHealth` - a CodeScene-style code health score from 1 to 10 for every file an edit touches.** A file starts at 10 and loses points per smell: Brain Method (complex and large, 1.5), Deep Nested Complexity (4+ nested `if`/loop/`switch` levels, 0.75), Complex Method (10+ branches, 0.5), Large Method (over 70 non-blank lines, 0.5), Bumpy Road (2+ top-level chunks of nested logic, 0.5), Excess Function Arguments (over 4 parameters, 0.25), Complex Conditional (3+ operands joined by `&&`/`||`, 0.25), Low Cohesion (a type whose instance members fall into 3+ groups that share no field, auto-property or primary-constructor parameter and do not call each other - LCOM4 from syntax; static and test methods, partial types, and members that touch no visible state and call no member - parameter-only overrides, `field`-keyword properties, members using inherited state - are left out, 1.0), Code Duplication (a function whose body of 40+ tokens repeats an earlier one in the file with only names and literals changed, test methods left out, 0.5 per copy) and Large File (over 1 000 non-blank lines, 1.0), floored at 1.0. A Brain Method also counts as a Complex and a Large Method, so one costs 2.5. The history-based CodeScene biomarkers - developer congestion and change coupling - are not scored, because the edit gate reads syntax only; they are logged as `I895` (closes the rest of `I894`). A new file scoring below the rule's `limit` (default **9**), or an existing one whose score drops while below it, is reported as `TERSE114  <path>:1  <file>  code health 7.5 (Brain Method Orders.Classify, ...) is below 9`, naming the three heaviest smells and the members carrying them. Like every other policy rule it **warns by default** and is on only where a `.terse.json` declares a `policy` section; `"codeHealth": {"limit": 8, "action": "reject"}` makes it refuse, `"codeHealth": false` turns it off, and `terse install`'s home file gains the row at its default. `analyze` reports it across existing code. Unlike the other rules a worsened score counts as introduced, because a decline is what the score exists to catch; a file compiled into several documents (multi-targeting) is compared on its lowest score, so targets that merely score differently are never charged. A `.terse.json` whose top-level `"action": "reject"` sets every rule now applies it to `TERSE114` too, and an existing home file gains a `codeHealth` row at `warn` on the next `terse serve`. Covered by `Assess_ForATypeWithThreeUnrelatedResponsibilities_ChargesLowCohesion`, `Assess_ForTwoMethodsThatDifferOnlyInNamesAndLiterals_ChargesCodeDuplicationOnTheCopy`, `Introduced_ForTwoDocumentsOfOneFileWhoseDifferentScoresBothHold_ChargesNothing`, `CodeHealthTests`, `Inspect_ForAFileBelowTheCodeHealthThreshold_WarnsNamingTheSmells`, `Introduced_ForAFileWhoseCodeHealthDeclined_ChargesIt`, `Introduced_ForAFileWhoseCodeHealthHeldOrImproved_ChargesNothing`, `Parse_WithCodeHealthSetToReject_RejectsBelowItsOwnThreshold`, `WriteText_ForAnUnhealthyFileUnderTheDefaultPolicy_LandsWithACodeHealthWarningAndAnalyzeReportsIt`, `WriteText_ForAnUnhealthyFileWithNoPolicySection_LandsWithNoCodeHealthLine` and `AddMember_WithAMethodThatDropsTheFileBelowTheCodeHealthThreshold_IsRolledBackNamingTerse114`.

### Changed

- **`TERSE111 nestingDepth` defaults to 3 nesting levels instead of 4**, the default of SonarSource rule S134 and the nesting-depth warning CodeScene's documentation configures, so `if`/loop/`switch` nesting is reported at the same 4 levels where code health charges Deep Nested Complexity, and one level sooner when `try`, `using` or `lock` add to it. A home `.terse.json` that already records `"limit": 4` keeps it. Covered by `Inspect_ForFourNestedBlocks_ReportsNestingDepthAgainstTheDefaultLimitOfThree`.
- **Response format: a policy finding renders `<measured> <relation> <allowed>`, so `TERSE114` reads `is below 9` where every other rule still reads `exceeds N`.** `analyze` diagnostics carry the same relation.
- **`README.md` and `NUGET_README.md` are rewritten for people**: three pillars - tokens, speed, code quality - with less prose and fewer code blocks, the full tool table kept.

## [0.82.1] - 2026-11-07

### Fixed

- **0.82.0 was tagged but never published: its release run stopped at the test step on one E2E whose settle loop gave the watcher 5 s to go quiet.** `ChangedFiles_InALinkedWorktreeRepeatedWithNoEventInBetween_ReplaysTheListingAsUnchanged` passed on all three CI legs at the same commit and timed out on the release runner, so its settle loop now waits up to 30 s. `WriteText_ANewFileWhoseOnlyErrorIsAnUnresolvedName_LandsAndSaysItWasNotRolledBack` retried a create after an `ERROR Transient` that had already landed the file, so the retry answered `no change` without the note it asserts; it now deletes the half-landed file before retrying (`TransientWrites.WriteNewAsync`). No product code changed. This release carries everything listed under 0.82.0.

## [0.82.0] - 2026-11-07

### Added

- **`find_usages symbolIds=`, `diff_symbols paths=`, `build projects=`, `list_tests projects=`, `xaml_validate paths=` and `analyze exclude=` are real parameters (I856).** These spellings were refused as unrecognized - 48 refusals in the week to 2026-11-07, `build projects` 8, `analyze exclude` 7, `find_usages symbolIds` 5, `xaml_validate paths` 5. `find_usages symbolIds=[...]` answers up to 20 symbols, each under its own id line with its own reference list, or its own blast radius with `impact=true`, an id that does not resolve reported `NOT_RESOLVED` inline under an `N/T symbols` summary. `diff_symbols paths=[...]` maps up to 10 pathspecs, OR-ed, in one git diff, as `changed_files paths=` does. `build projects=[...]` and `list_tests projects=[...]` run up to 10 projects one after another, each under its own project line with an `N/T projects` summary, refused beside `project=`. `xaml_validate paths=[...]` checks up to 10 files, each under its own path line, a missing one `NOT_FOUND` inline. `analyze exclude=<glob>` drops the files the glob names after `path=`, `paths=` or `changed=true` selected them - alone it scopes the pass to every other document, as `path=` does, and ends `NOTE exclude= scopes this pass to the documents it keeps ...` because a diagnostic with no file is then not reported - and refuses naming the glob when it drops every file. A batch of `find_usages symbolIds=` keeps the `resolved from name:` caveat of an id that matched only by name. None is an alias onto a single-valued parameter (I833). `ToolCensus.SiblingParameterExempt` loses `find_usages symbolIds` and `diff_symbols paths` and gains `clean projects` and `rerun_failed projects`, so the set stays at 30. Two same-meaning aliases land with it: `search_regex patterns` to `queries` and `find_registrations service` to `query`. Covered by `FindUsages_WithSymbolIds_AnswersEachSymbolUnderItsOwnIdLine`, `DiffSymbols_WithPaths_MapsEveryPathspecOrEdAndNothingOutsideThem`, `Build_WithProjects_BuildsEachUnderItsOwnProjectLine`, `Build_WithProjectAndProjects_IsRefusedRatherThanDroppingOne`, `ListTests_WithProjects_ListsEachUnderItsOwnProjectLine`, `XamlValidate_WithPaths_ValidatesEachFileUnderItsOwnPathLine`, `Analyze_WithExclude_DropsTheFilesTheGlobNamesAndRefusesWhenItDropsEveryOne`, `Apply_BindsASiblingToolsBatchSpelling_ToThisToolsOwnBatchParameter` and `Apply_BindsAnObservedScalarSpelling_ToTheParameterOfTheSameMeaning`.
- **`analyze` takes `timeoutSeconds` (1-3600, default 600, clamped like `build`) and answers a pass that runs out of time as `PARTIAL` instead of running unbounded (I865).** One analyze call ran 25 267 s (7.0 h), 82% of a week's analyze wall time, and nothing bounded it. One linked deadline now covers each project's compilation, compiler diagnostics and analyzers, and the dead-code scan. A project unfinished by it contributes nothing to the answer, and the answer ends `PARTIAL k of n project(s) analyzed by the N s deadline - not analyzed, so absent from this answer: <names>` plus `next: analyze paths=[...]`, naming the in-scope files of those projects, or their directories when the call was unscoped or the files exceed 10. An unfinished dead-code scan says no TERSE001 finding is reported. A partial pass is never replayed by the identical-call gate and never becomes a `sinceLast` baseline; a partial `sinceLast` pass says `no delta: this pass is PARTIAL` instead of labelling every finding new. `gate` is unchanged. Covered by `AnalyzeAsync_WithADeadlineAlreadyPassed_NamesEveryProjectUnanalyzedAndTheCallThatCoversThem`, `AnalyzeAsync_ScopedToAFileWithADeadlineAlreadyPassed_NamesThatFileNotItsProjectDirectory`, `AnalyzeAsync_WithDeadCodeAndADeadlineAlreadyPassed_SaysTheDeadCodeScanDidNotFinish`, `AnalyzeAsync_WithNoDeadline_AnswersTheWholePassWithoutAPartialLine`, `AnalyzeAsync_APartialPass_IsNotRecordedAsTheSinceLastBaseline`, `AnalyzeAsync_WhenTheCallerCancels_ThrowsRatherThanAnsweringPartial`, `Rememberable_ForAPartialOrFailedAnswer_IsFalseSoAnIdenticalRetryRunsAgain` and `Analyze_WithTimeoutSeconds_AnswersAPassThatFinishesInsideItWithoutAPartialLineAndClampsZero`.

### Changed

- **Response format: the `NOTE a .cs text edit is compile-gated without force=true; ...` line that ended every successful unforced `.cs` `edit_text` and `write_text` now prints on each tool's first such answer in a process only (I870).** It is a standing offer like `containers=true names …`: later answers drop the line, `verbose=true` prints it every time, and `TERSE_OFFERS=always` restores it on every call. Measured at 1 204 notes a week, 30 tokens each. Covered by `EveryStandingOffer_IsPrintedOncePerToolPerProcess_AndEveryTruncationSteerOnEveryCall` and `EditText_WithoutForceOnACompiledFile_LandsThroughTheCompileGate`.
- **Response format: `changed_files` prints its unscoped `next: diff_symbols - maps each hunk onto the declaration that contains it` line once per server process (I871).** It is a constant standing offer (209 answers a week), now routed like the containers and listing offers: it appears on the first answer that carries it and `TERSE_OFFERS=always` keeps it everywhere. A steer naming `baseRef=` or `path=` still prints every time. `HEURISTIC  text match` (the response's confidence tag), the `condensed=true` caveat and the `no file matched` remedy on an empty answer are unchanged. Covered by `EveryStandingOffer_IsPrintedOncePerToolPerProcess_AndEveryTruncationSteerOnEveryCall`.
- **Response format: a nested `CLAUDE.md` whose text this session was already shown whole arrives as one line, not again (I860).** The folder-rules ledger recorded a rule by its path only, so a git worktree's copy of a rules file - `cTraderDev-XT-19361\UnitTests\CLAUDE.md` beside `cTraderDev\UnitTests\CLAUDE.md`, 18 169 bytes each - was injected whole a second time, both copies even landing in one answer. A section shown whole now also records the SHA-256 of its text (`~/.terse/folder-rules/<session>/C<hash>`), and a later rule with the same text, in the same answer or a later one, renders `--- <path> --- the same text as <first> above` (or `... a rules file this session was already shown whole`), binds its own folder, and counts as delivered whole for the write gate; a compaction forgets the hashes with the rest. The overflow note now says the rest arrives with the next terse read or write. Covered by `PostToolUse_ForTwoRuleFilesWithTheSameText_InjectsTheTextOnceAndPointsTheSecondAtTheFirst`, `PostToolUse_ForAWorktreeTwinOfRulesTheSessionWasShown_PointsAtThemInsteadOfResendingTheirText`, `PreToolUse_ForAWriteBelowAWorktreeTwinOfRulesShownWhole_DeniesWithAPointerNotTheText` and `SessionStart_AfterACompaction_ForgetsTheTextSoAWorktreeTwinCarriesItAgain`.
- **Response format: a listing tool names unseen folder rules instead of injecting them (I869).** Folder-rules injection was 21.8% of all tool-result characters in a week, ~81% of it riding on listing calls whose hits merely named a file below a folder. After `search_symbols`, `search_text`, `search_regex`, `find_files`, `find_usages`, `find_implementations`, `find_registrations`, `list_endpoints`, `changed_files`, `diff_symbols`, `diff_text`, `history`, `get_diagnostics`, `list_projects`, `solution_projects`, `list_tests`, `resx_files`, `resx_find`, `resx_usages`, `xaml_find` and `razor_find`, the hook now answers one `rules: <path> - read it before editing below its folder` line per unseen folder, once per session; the text arrives whole with the first terse read below it, and a terse write below it is still denied with the text until it has. Covered by `PostToolUse_ForAListingThatNamesAFileBelowUnseenRules_InjectsOnePointerPerFolderAndNoText`, `PostToolUse_ForAReadAfterAListingPointedAtTheRules_InjectsTheirTextWhole`, `PreToolUse_ForAWriteAfterAListingPointedAtTheRules_IsDeniedWithTheirText`, `Listings_AreAdvertisedToolsThatNeverWriteAndExcludeTheReads` and `GuardFolderRules_PointsAtANestedClaudeMdAfterATerseListing_AndStillDeniesAWriteBelowIt`.
- **Response format: an `add_member typeSymbolIds=` batch refused by `NameTaken` ends `retryWith=rN`, and the token holds the batch without the declarations those types already have (I857).** An 11-type batch refused on one duplicate used to hold nothing, so the fix re-sent the whole payload. `retryWith=rN` alone now lands the rest; `replace_symbol retryWith=rN append=true symbolIds=[...] declarations=[...]` lands it while changing the existing member. A batch whose every declaration exists holds nothing, and a single `typeSymbolId=` call is unchanged. Covered by `AddMember_ABatchRefusedByNameTaken_HoldsTheRestUnderATokenThatLandsWithoutTheDuplicate`.
- **Response format: a misspelled parameter whose value is an array is steered to an array parameter (I858).** The did-you-mean hint ranked candidates by name alone, so `replace_symbol symbols=[...]` answered `symbols -> symbol?`, a single-string parameter. An array value (or a string that reads as one) now prefers the tool's array parameters - synonym, then prefix, then the longest shared prefix of at least four characters - and falls back to the old ranking: `symbols -> symbolIds?`, `querys -> queries?`. Covered by `ARejectedParameterName_IsSteeredToAParameterOfTheArgumentsOwnKind`.
- **Response format: `build`, `run_tests`, `rerun_failed` and `list_tests` queue behind a build or test call already running for the same solution, for up to their own `timeoutSeconds`, then run, instead of answering `RunInFlight` at once (I864).** 66 of 70 `RunInFlight` answers in a week were a later call issued while an earlier, harness-backgrounded run was still going. `RunInFlight` now means that run outlasted the whole budget, and says `it was still running after this call queued behind it for its whole Ns timeoutSeconds`; `clean` still refuses at once, and a queued `noBuild=true` run judges its binaries' staleness after the run it waited behind, not when it was queued. Covered by `EnterAsync_WhileARunHoldsTheSolution_WaitsForItToLeaveAndThenEnters`, `EnterAsync_WhenTheHolderOutlastsTheWait_AnswersTheHolderAndLeavesItHolding`, `EnterAsync_WithNoWait_RefusesAtOnceAndNamesTheHolder`, `ABuildIssuedWhileARunIsInFlight_QueuesBehindItAndThenRuns_InsteadOfAnsweringRunInFlight` and `ASecondRunIssuedWhileOneIsStillInFlight_NamesTheRunThisProcessStarted_InsteadOfBuildingIntoItsLocks`.
- **Response format: `workspace_status` with several workspaces loaded and no `workspace=` answers one line per workspace instead of `AmbiguousWorkspace` (I862).** Each line is `<solution path>  worktree=<name> branch=<branch>  projects=N`, followed by that workspace's `WARNING workspace=diverged` or `WARNING subset` line when it has one, then `pass workspace= for one workspace's full status`; `verbose=true`, `tools=true` and `guard=`/`guards=` still need one workspace and still refuse. Covered by `WorkspaceStatus_WithNoHintAndTwoWorkspacesLoaded_AnswersOneLinePerWorkspaceInsteadOfRefusing`.
- **Response format: past the cap, `analyze`, `get_file_outline` and `read_text` answer the first 10 `paths=` and `get_symbol_source` the first 20 `symbolIds=`, then name the rest in `next:` instead of refusing or dropping them (I868).** An 11th `paths=` entry used to answer `ERROR InvalidArgument ... more than the 10 one call answers`, and a 21st symbolId was silently dropped. The answer now ends `PARTIAL 10 of N paths answered, 10 per call - the rest, with this call's other arguments:` and `next: <tool> paths=["..."]`, with JSON-quoted entries and `ref=` / `path=` carried. A blank entry, or an `analyze` entry with a comma or a brace, is still refused anywhere in the list; `find_files`, `search_text`, `search_regex`, `changed_files`, `diff_text` and `gate` still refuse an 11th entry. Covered by `ReadText_WithABlankPathEntry_IsRefusedByName_AndAnEleventhEntryIsNamedInNextRatherThanRefused`, `GetFileOutline_WithElevenPaths_OutlinesTheFirstTenAndNamesTheEleventhInNext`, `GetSymbolSource_WithMoreIdsThanOneCallAnswers_NamesTheRestInNextRatherThanDroppingThem`, `Analyze_WithElevenPaths_AnalyzesTheFirstTenAndNamesTheEleventhInNext`, `Spill_WithElevenEntries_AnswersTheFirstTenAndKeepsTheEleventhVerbatim`, `Spill_WithABlankEntryPastTheTenth_IsRefusedRatherThanSpilled`, `Combine_WithElevenEntries_StillRefusesForTheToolsThatDoNotSpill`, `Trailer_NamesTheOverflowAsAReadyCallCarryingTheArgumentsThatChangeItsMeaning` and `Next_QuotesEveryEntryAsAJsonStringSoTheLineIsAReadyCall`.
- **Response format: `ref=` combines with `paths=` on `read_text` and `get_file_outline`, and with `symbolIds=` on `get_symbol_source` (beside `path=`) (I868).** It used to answer `ERROR InvalidArgument: ref= reads one file at a git ref and cannot be combined with paths=` (or `symbolIds=`). Every entry is now read at the one ref; `get_file_outline` prints its `at <ref> - the ids above address that revision's text` line once; `get_symbol_source` runs one `git show` for all its ids and answers a miss `NOT_RESOLVED <id>` inline; a `read_text` batch that runs out of `maxChars` names the rest with the same `ref=`. Covered by `ReadText_AtARefWithPaths_ReadsEveryEntryAtThatRef`, `GetFileOutline_AtARefWithPaths_OutlinesEveryEntryAtThatRefAndSaysSoOnce` and `GetSymbolSource_AtARefWithSymbolIds_AnswersEveryIdFromThatRevision`.

### Removed

- **The `PostToolBatch` batch nudge is gone (I866).** With every eligible batch nudged, the next message was multi-call 27.5% and then 26.2% for two weeks, below the 28.0% held-arm baseline and the 28.3% corpus share, so it bought nothing for ~166 000 tokens a week. The hold-out the drop rule asked to re-run was itself deleted in I779, so this decision is taken on the two measured weeks. `terse guard --post-batch` stays registered and now only lifts the folder-rules hold on a response's sibling writes; it writes nothing and exits 0, so an existing settings.json needs no change. `TERSE_NUDGE_LOG` and `~/.terse/batch-nudge.log` are no longer written. Covered by `DispatchAsync_ForAPostToolBatchOfOneTerseReadCall_WritesNothingAndExitsZero`.

### Fixed

- **Two `edit_text` or `write_text` calls on one plain file issued in parallel no longer lose one of them (I853).** The I839 write ledger covered workspace documents only, so two calls on one `.md`, `.json` or `.csproj` each wrote from their own read and the later one silently dropped the earlier change. A plain-file write now takes that path's gate, re-reads the file and lands only when it still holds the text this call read; otherwise it answers `ERROR EditConflict: <path> changed after this call read it ...` and writes nothing, so the other change is kept. Covered by `StoredIfUnchangedAsync_WhenAnotherWriteLandedAfterThisCallRead_RefusesAndKeepsTheOtherWrite`, `StoredIfUnchangedAsync_ForTwoParallelWritesFromOneRead_LandsExactlyOneAndRefusesTheOther` and `EditText_TwoParallelEditsOfOneMarkdownFile_NeverAnswerAppliedForAnEditTheFileLost`.
- **A denied compound re-issues a quoted heredoc verbatim (I854).** The "re-issue each in Bash as it stands" list split a heredoc body at every `;`, `&&` and `|` in it and joined the pieces back with newlines, so re-issuing a `git commit -F - <<'EOF'` committed a mangled message. Each unreplaced segment is now cut from the original command text, and the segment that opens a heredoc carries its whole body and terminator. Covered by `Guard_ForADeniedChainCarryingAQuotedHeredoc_ReissuesItsBodyVerbatim`.
- **The guard allows a `for` loop whose every word is a literal path outside the .NET tree (I861).** `for r in /tmp/a /tmp/b; do find "$r" | wc -l; done` was denied naming `'$r' is not assigned in this command`, because that denial was returned before the loop was unrolled. Such a denial is now judged again, one pass per word, and lifted only when every pass is allowed, every `$NAME` in the command is a loop variable, no word carries `$`, a backtick, `(`, `)`, `<` or `>`, the command makes no assignment the guard resolves, and the loop variable is never rebound (`read r`, `r=...`). A loop over an in-tree word, over `$(...)` or naming another unset variable still denies. Covered by `Guard_ForALoopWhoseEveryWordIsALiteralPathOutsideTheTree_AllowsTheReadItsVariableNames` and `Guard_ForALoopOverAnInTreeWordOrAVariableItCannotBind_StillDeniesTheRead`.
- **`change_signature` no longer refuses a change because a `nameof` or `cref` names an interface or base member in a document whose syntax root Roslyn had released (I859).** The reference was classified from `SyntaxTree.TryGetRoot`, which answers false for a released recoverable root, so the reference counted as a call nobody could rewrite; both the cascaded and the direct path now classify from the awaited root. Covered by `BindsArgumentsAsync_ForANameofInATreeWhoseRootWasReleased_RecoversTheRootAndIsFalse` and `BindsArguments_ForANameofOrACrefReference_IsFalseAndForACallIsTrue`.
- **`search_text`, `search_regex` and `find_files` with no `workspace=` answer from the one loaded workspace their glob selects files in (I838).** With several loaded, each root's path index is matched against `glob=`/`paths=`/`globs=` exactly as the search matches it; when one root selects a file that workspace answers, and when two or none do the call still answers `AmbiguousWorkspace`. Symbol-addressed tools are unchanged: proving a name resolves in one compilation only would first realize every other workspace's compilations. Covered by `SearchTextAndFindFiles_WithAGlobOnlyOneLoadedRootHolds_AnswerFromItInsteadOfAmbiguousWorkspace`, `ResolveSelecting_ForAGlobOnlyTheOuterOfTwoNestedRootsSelects_PicksTheOuterOne`, `ResolveSelecting_ForAGlobBothNestedRootsSelect_StaysAmbiguous` and `ResolveSelecting_ForAGlobNoRootSelects_StaysAmbiguous`.
- **A `workspace=` naming a worktree that several loaded solutions share picks the one whose solution file sits at the worktree root, and says so (I855).** The answer ends `workspace=<solution> (<worktree>) - the worktree name matches N loaded solutions and this one sits at its root; pass the solution file name for another`, `build` and `run_tests` included; when none or two sit at the root, or the tied solutions are in different checkouts that share a directory name, it still answers `AmbiguousWorkspace`. Covered by `OneCheckout_ForTwoCheckoutsInDifferentParentsThatShareADirectoryName_IsFalse`, `SearchSymbols_WithAWorktreeNameTwoLoadedSolutionsShare_AnswersFromTheOneAtItsRootAndSaysSo`, `Detect_ForASolutionAtTheWorktreeRootAndOneBelowIt_RecordsTheRootSoOnlyTheFirstSitsAtIt` and `Resolve_WithAWorktreeNameTwoSolutionsBelowItsRootShare_StaysAmbiguous`.

## [0.81.0] - 2026-10-31
### Added

- **`load_workspace replace=true` unloads every other loaded solution once this one loads**, so a session that loaded the wrong sibling first no longer needs `workspace=` on every later call. The answer ends `replace=true - unloaded <names>`. Covered by `LoadWorkspace_WithReplace_UnloadsTheSubsetSoTheWiderSolutionAnswersAlone`.
- **`rename_symbol renameFile=true` also renames the file of a top-level type named after it**, `Old.cs` to `New.cs`, through the same path `move_type_to_file` takes, so a type rename is one call instead of two; a dry run says the file will follow. Covered by `RenameSymbol_WithRenameFile_RenamesTheTypeAndTheFileNamedAfterIt`.
- **A batch parameter that two tools of one group declare is declared, aliased or exempted with a written reason on every other tool of that group (I833).** A census over `tools/list` discovers every array-typed parameter two tools of a `ToolGroups` group share and fails on a tool of that group that neither declares nor aliases it, unless `ToolCensus.SiblingParameterExempt` (30 reasoned entries, ratcheted by `MaxSiblingParameterExemptions`) says why. Nine aliases land with it, each a parameter of the same meaning: `symbols` to `symbolIds` on `get_type_outline`, `get_symbol` and `get_symbol_source`; `symbolIds` to `typeSymbolIds` on `add_member`; `paths` to `globs` on `find_files`; `globs` to `paths` on `search_text` and `search_regex`; `context` to `unified` on `diff_text`; `newSource` to `declaration` on `replace_symbol`. No advertised schema changes. Covered by `EveryBatchParameterTwoToolsOfAGroupDeclare_IsDeclaredAliasedOrExemptOnEveryOtherToolOfThatGroup`, `Apply_BindsASiblingToolsBatchSpelling_ToThisToolsOwnBatchParameter`, `Apply_BindsAnObservedScalarSpelling_ToTheParameterOfTheSameMeaning` and `GetTypeOutline_GivenTheSymbolsSpellingOfItsBatch_OutlinesTheNamedType`.
- **Response format: `find_usages impact=true` appends the files git history co-edits with the symbol's file (I837).** After the EXACT records come up to five files that changed in at least two of the last 200 commits touching the declaring file (`git log --full-diff` over that file), one line each as `<path>  HEURISTIC  co-changed  commits=N`, excluding the declaring file and every file already listed. They are not counted in `affected files`, and a tree with no git history, or a failed `git log`, adds nothing. Covered by `FindUsages_WithImpact_AppendsTheFilesGitHistoryCoChangedWithTheDeclaringFile_AfterTheExactOnes` and `Lines_ForFilesThatChangedWithTheDeclaringFile_RanksThemByCommitCountAndCountsOnlyCommitsThatTouchedIt`.
- **`change_signature` takes `arguments=` and rewrites every caller (I822).** Every call is rewritten by parameter name: a kept parameter keeps the caller's argument wherever the new list moves it, a removed one drops it, and an added one takes its value from the new optional `arguments=`, written as named arguments (`arguments="retries: 3"`) naming only parameters the new list adds. `parameters=` is unchanged. A call the name mapping cannot place - through an interface or base member, a method group, an expanded `params` call, or a renamed parameter with no `arguments=` value - could still compile with its values moved, so the whole change is refused naming each such call; a `nameof` or `cref` reference binds no arguments and never refuses it. The rewritten list keeps each parameter on its own line where the original did: adding one to a multi-line list used to collapse it and end it `)    {`. Covered by `ChangeSignature_AddingAParameterWithAnArgument_RewritesEveryCallerInTheDryRun`, `ChangeSignature_WithAnArgumentForAKeptParameter_IsRefused`, `ChangeSignature_OnAnExpressionBodiedMethod_KeepsTheSpaceBeforeTheArrow`, `Kept_AMultiLineListGainingAParameter_KeepsEveryParameterOnItsOwnLine`, `Rearranged_AReorderAndAnAddedValue_MovesEachArgumentByNameAndInsertsTheValue`, `ChangeSignature_OnAnImplementationCalledThroughItsInterface_RefusesAndNamesTheCallItCannotRewrite`, `Rearranged_AnExpandedParamsCall_CannotBePlacedByName`, `Rearranged_ARenamedParameterWithNoValue_CannotBePlacedByName`, `Rearranged_ARemovedParameter_DropsOnlyItsArgument`, `Rearranged_ARemovedParameterBesideAnOmittedOptional_DropsOnlyItsArgument` and `BindsArguments_ForANameofOrACrefReference_IsFalseAndForACallIsTrue`.

### Changed

- **Response format: `read_text` caps `maxChars` at 47 104 characters instead of 131 072, and charges the line-number gutter and line breaks against it (I828).** Claude Code saves an MCP text result over 50 000 characters to a file only built-in tools can read, and a `maxChars=131072` read answered 132 364 characters. A read clipped at the ceiling says `maxChars stops at 47104`; a clipped `ranges=` read continues with `next: ranges=[...]` instead of a `startLine=` that `ranges=` refuses; a `paths=` batch that runs out names the `paths=[...]` it did not reach instead of "raise maxChars". Covered by `ReadText_WithMaxCharsAboveTheCeiling_AnswersUnderTheClientInlineLimit`, `ReadText_WhenARangesReadIsClipped_ContinuesWithTheRangesStillUnread` and `ReadText_WithSeveralPaths_NamesThePathsTheBudgetDidNotReach`.
- **Response format: the compile gate skips dependent projects when every change lies inside member bodies, and says `gate=project` (I832).** When each changed document is top-level equivalent to its prior version - only block or expression bodies, accessor and constructor bodies, local functions or non-const field initializers moved - a dependent cannot gain an error, so only the edited projects are diagnosed. Signatures, attributes, modifiers, const values, default parameter values, property and constructor initializers, any `#nullable` directive in the file, any document declaring a `struct`, and any change in source-generated declarations keep the full gate. The note is printed only when dependents were actually skipped. Covered by `ReplaceSymbolBody_ABodyOnlyEditWithADependentProject_GatesTheEditedProjectOnlyAndSaysSo`, `ReplaceSymbol_ASignatureChangeWithADependentProject_StillGatesTheDependentAndNamesItsError`, `ReplaceSymbolBody_ABodyOnlyEditThatBreaksTheEditedProject_IsStillRolledBack`, `ReplaceSymbolBody_ABodyOnlyEditInAProjectNothingDependsOn_DoesNotSayGateProject`, `ReplaceSymbolBody_ABodyOnlyEditApplied_AnswersTheCondensedLineWithGateProject` and `BodyOnly_ComparingTwoVersionsOfADocument_NarrowsOnlyWhenNoDeclarationCouldChange`.
- **Response format: a `replace_symbol`, `replace_symbol_body` or `add_member` dry run that would land ends `retryWith=rN applies this preview` (I824),** as `write_text` already does, and replaying the token with the same tool applies exactly what was previewed - `symbolIds=`/`declarations=`, `add=`/`addTo=`, `usings=`, `rename=` and placement included. An `add_member` token now also holds `before=`/`after=`/`position=`. A dry run that would be rolled back holds none. Covered by `ReplaceSymbolBody_ADryRunThatWouldLand_HoldsItSoTheTokenAppliesThePreview`, `ReplaceSymbol_ADryRunOfABatchThatWouldLand_HoldsItSoTheTokenAppliesThePreview`, `AddMember_ADryRunThatWouldLand_HoldsItSoTheTokenAppliesThePreviewAtItsPlacement` and `ReplaceSymbolBody_ADryRunThatWouldBeRolledBack_HoldsNoToken`.

### Fixed

- **Two edits of one file issued in parallel no longer lose one of them.** Every edit re-based the whole text of each document it changed onto the current solution, so a long `rename_symbol` that read a file before a parallel rename rewrote it put the stale text back and still answered `applied`. Each call now records the write generation it read; a commit whose document was rewritten since - by another call, or an external edit the watcher absorbed - is refused with `ERROR EditConflict: <path> changed after this call read it ... nothing was written, so that change is kept`. Covered by `TryApplyAsync_WhenAnotherCallRewroteTheDocumentAfterThisCallRead_RefusesAndKeepsTheOtherEdit` and `TryApplyAsync_ForTwoSuccessiveEditsOfOneCall_LandsBoth`.
- **Response format: a subset solution says it is one.** `workspace_status` and `list_workspaces` print `WARNING subset - <sibling> beside it holds N project(s) <loaded> does not load (...)` when a `.sln`, `.slnx` or `.slnf` beside the loaded one holds projects it lacks; `find_usages` and `find_implementations` end `NOTE incomplete - ...; references from those projects are not counted`; and a `path=` naming a file that exists on disk but belongs to such a project answers `DocumentNotFound: '<path>' exists on disk but is not a document of the loaded <solution>: it belongs to <project>, which <sibling> beside it holds`, with a `load_workspace ... replace=true` remedy. Covered by `ASubsetSolution_IsNamedByStatusUsagesAndAMissingDocument`.
- **`gate path=` and `gate paths=` default to `baseRef=HEAD` on a git tree, like the changed-file default.** They gated whole files, so a one-method change got pre-existing private members rewritten to `static` by `CA1822`; now only the lines the tree changed are fixed and the rest folds to `preExisting=N`. `baseRef=""` or `solution=true` gates whole files. Covered by `Gate_OverAPathWithNoBaseRef_FixesOnlyTheLinesTheWorkingTreeChanged_AndBaseRefEmptyFixesTheWholeFile`.
- **`edit_text edits=[...] usings=[...]` across several files lands each using only in the files that use it**, as `add_member typeSymbolIds=` already did; a using no file needs still lands in every file, and the need is judged against the whole batch, so a type another file of the same batch adds counts. Covered by `EditText_AcrossFilesWithUsings_LandsEachUsingOnlyInTheFilesThatNeedIt`, `EditText_AcrossFilesWithAUsingNoFileNeeds_StillLandsItInEveryFile` and `EditText_AcrossFilesWithAUsingForATypeTheSameBatchAdds_LandsItInTheFileThatUsesThatType`.
- **A `write_text files=[...]` refused for overwriting an unrelated file ends with a `retryWith` token holding the whole batch**, so the retry is `retryWith=rN overwrite=true` instead of re-sending every file. Covered by `WriteText_AFilesBatchRefusedForOverwritingAnUnrelatedFile_HoldsTheBatchSoTheRetryIsATokenAndOverwrite`.
- **Guard: a `git show <ref>:<path>` piped through stdout-only filters (`sed`, `tr`, `cut`, `sort`, `uniq`, `iconv`, `dos2unix`) into `git hash-object` or a byte digest runs**, so `git show HEAD:x | sed ... | git hash-object -w --stdin` index plumbing is no longer denied; one that still reaches the screen - `| tee /dev/stderr | sha256sum` included - is denied as before. Covered by `Guard_ForARevisionReadPipedIntoAByteComparison_AllowsIt` and `Guard_ForARevisionReadThatStillReachesTheScreen_KeepsDenyingIt`.
- **Guard: a built-in `Write` or `Edit` of a `.cs` file whose directory sits in no .NET tree is allowed** - a content blob under `%TEMP%` is no project's source. `Read` and `Glob` keep their rows. Covered by `Guard_ForAWriteOfACSharpFileWhoseDirectorySitsInNoDotNetTree_AllowsIt` and `Guard_ForAWriteOfACSharpFileInsideADotNetTree_KeepsDenyingIt`.
- **Response format: a guard denial over a `$NAME` the command never assigns says so** - `'$T' is not assigned in this command, so where it points cannot be judged` - and `workspace_status guard=` prints that reason without `verbose=true`. Covered by `Guard_ForATextReadOfAVariableThisCommandNeverAssigns_DeniesItNamingTheVariable`.
- **An explicit interface implementation resolves by its `#` spelling and pairs with its own declaration.** `Awkward.Fixture#Trading#IHandler#Handle` answered `NOT_RESOLVED` while listing that very id as the nearest member, a bare name with `path=` now finds an explicit implementation the file declares, and `replace_symbol symbolIds=` no longer refuses `int IHandler.Handle(...)` as declaring a different name. Covered by `GetSymbolSource_ForAnExplicitImplementationNamedByItsHashSpelling_ResolvesIt` and `ReplaceSymbol_PairingAnExplicitImplementationWithItsOwnDeclaration_IsNotRefusedAsMisnamed`.
- **`replace_symbol` with several members in one `declaration` keeps one blank line between them.** A payload that already carried the blank line lost it; one that did not now gains it. Covered by `ReplaceSymbol_WithTwoMembersInOneDeclaration_SeparatesThemByOneBlankLine`.
- **Response format: an outline names the members under an inactive `#if`.** `get_type_outline` and `get_file_outline` answer from one target framework of a multi-targeted project, so `contains="Async"` reported `0 of 55 members` for an interface whose async members sit under `#if NET`; each type now ends `HEURISTIC N member(s) under an inactive #if not shown (this outline answers for <symbol>): names...`, filtered by `contains=`. Covered by `GetTypeOutline_OfATypeWithAMemberUnderAnInactiveIf_NamesItAndTheFrameworkItAnswered`.
- **An edit's diff and `changedLines=` count what changed when a large region moves (I823).** A changed region over the 2 000 000-cell alignment table was split at one unique line nearest its middle, unchecked, so a helper holding a line moved out of a replaced member paired the two ends of the file and reported everything between as removed and re-added - `changedLines=2753` for a `+215 -15` batch. The split now anchors on every line unique to both versions that keeps its order (patience diff). Covered by `Report_ForABlockMovedFromTheMiddleOfALargeFileToItsEnd_CountsTheMoveNotEveryLineBetween`.
- **A write in the same parallel batch as a `read_text` of a nested `CLAUDE.md` is denied with the rules until the batch ends (I825),** the explicit-read twin of the injection hold. Covered by `PreToolUse_ForAWriteSiblingOfAReadTextOfItsRuleFile_DeniesItWithTheRulesUntilTheBatchEnds`.
- **The parallel folder-rules injection test asserts what the ledger guarantees: each rule injected exactly once (I831).** A sibling whose hook starts after another call claimed the outer rule claims only the inner one, so the rules can arrive split across two answers of one batch, each once - the one ubuntu red of `PostToolUse_ForParallelCallsBelowTheSameRules_InjectsThemExactlyOnce`. Covered by `PostToolUse_ForASiblingThatClaimsTheInnerRuleWhileAnotherCallHoldsTheOuter_InjectsEachRuleOnceAcrossTheTwo`.
- **A multi-target project gets an external or ungated write on every target framework's document, and a NEW `.cs` file on every target framework's project (I826),** so the compile gate sees every framework. Covered by `WriteText_CreatingAFileBrokenForOneTargetFrameworkOnly_IsRolledBack` and `ExternalWrite_AddingCodeForEachTargetFrameworkApart_IsVisibleToEveryCompilationWithoutAReload`.
- **`edit_text row=`/`rows=` with `toPath=` accepts an `edits=` entry on the source file (I821)** and applies it, in the same write and the same dry-run diff, to the text the move leaves; an entry anchored on a row the move removes is refused and nothing moves. Covered by `EditText_WithRowsToPathAndAnEditsEntryOnTheSourceFile_AppliesItToTheTextTheMoveLeavesInOneWrite` and `EditText_WithRowsToPathAndASourceEditsEntryAnchoredOnTheMovedRow_IsRefusedAndMovesNothing`.
- **`add_member` on a body-less type opens a block body instead of writing the member after the `;` (I827)** - a positional record, `class C;`, `struct S;` or `interface I;`, through `add_member`, `add_member typeSymbolIds=` and `replace_symbol add=`. Covered by `AddMember_OnABodilessPositionalRecord_OpensABlockBodyAroundTheNewMember`, `AddMember_OnABodilessClass_OpensABlockBodyAroundTheNewMember` and `AddMember_WithTypeSymbolIdsNamingTwoBodilessTypes_OpensABlockBodyInEach`.
- **Response format: `rerun_failed` no longer ends with a `repeat #N of this exact rerun_failed call` note (I829).** The note compared argument text, which `rerun_failed` never carries. Covered by `Note_ForARepeatedRerunFailed_AnswersNothingBecauseNoArgumentNamesTheFailuresItReplays`, `Watched_IsExactlyTheBuildAndTestToolsWhoseArgumentsNameWhatTheyRun` and `RerunFailed_RepeatedWithNothingWrittenInBetween_StillRunsBecauseItsArgumentsDoNotNameItsFailureList`.
- **Guard: a `python -c`/`node -e` script counts as a write by its call, not by a quoted letter (I830).** The mode argument of `open(...)`/`fs.openSync(...)` is parsed, so `'w+'`, `'wt'`, `'r+'`, `'x'` and `Path(p).open('w')` route to `edit_text`, as do `fs.renameSync`, `fs.unlinkSync`, `fs.rmSync`, `fs.createWriteStream` and a one-argument `Path(p).replace(...)`; a read that calls `str.replace('b','a')` or `shutil.which(...)` is no longer routed as an edit. Covered by `Inspect_ForAScriptWriteByOpenModeOrAWriteCall_DeniesItAndRoutesToAWriteTool` and `Inspect_ForAScriptThatReadsWithAModeOrAStringReplace_IsNeverRoutedToAWriteTool`.
- **Response format: `read_text ref=` on a path neither the ref nor the working tree holds answers `ABSENT  <path> at <ref> and not in the working tree - nearest: ...` (I834)** instead of a raw `git exited 128` with a remedy naming `baseRef`; a ref that does not exist keeps its `ERROR` with a remedy naming `ref=`. Covered by `ReadText_AtARefOnAPathNeitherSideHolds_AnswersAbsentWithTheNearestPaths`, `ReadText_AtARefThatDoesNotExist_NamesRefInTheRemedyNotBaseRef` and `Around_AMissingDirectory_RanksTheNearestAncestorsFilesBySharedPrefix`.
- **Response format: a write the file system denies answers `ReadOnly` or `FileLocked` naming the file, not `InvalidArgument` (I835).** A read-only file is refused before anything is written - on linux and macos such a file was silently replaced and lost its mode; a replace still denied after every retry answers `FileLocked` with a retry remedy. Covered by `TextAsync_OverAReadOnlyFile_RefusesWithWriteDeniedAndLeavesTheFileUntouched`, `BytesAsync_OverAReadOnlyFile_RefusesWithWriteDeniedAndLeavesTheFileUntouched`, `Boundary_AWriteDeniedOverAReadOnlyFile_AnswersReadOnlyNamingTheFile`, `Boundary_AWriteDeniedOverAWritableFile_AnswersFileLockedRatherThanAnArgumentError` and `WriteText_OverAReadOnlyFile_AnswersReadOnlyNamingTheFileAndLeavesItUntouched`.
- **The batching steer no longer offers `paths=` for `read_text` calls it cannot carry (I836):** a call with `lines=`, `ranges=`, `occurrence=` or `ref=` breaks the run. Covered by `Steer_ForARefReadAfterARangedRefRead_SaysNothingBecausePathsCannotCarryEitherPerEntry`, `Steer_ForARangesReadThenALinesRead_SaysNothingBecauseEachRangeBelongsToItsOwnFile` and `Unbatchable_ClassifiesEveryParameterReadTextDeclares`.

## [0.80.0] - 2026-10-23
### Fixed

- **`gate` and `cleanup changed=true` apply code fixes only to the lines the working tree changed.** The reformat was already line-scoped, but the code fixers saw the whole document, so `gate baseRef=HEAD` rewrote an untouched line of a touched file - a field report found `Succeed != true` turned into `!Succeed` on a line nobody edited. A diagnostic outside the touched lines is now left alone and still counted `preExisting=`. Covered by `Gate_WithBaseRef_FixesOnlyTheLinesTheWorkingTreeChangedInsideAChangedFile`.
- **Response format: `STALE` no longer counts writes outside the run's workspace.** The edit counter is process-wide, so a write to another loaded workspace - a sibling agent worktree under `.claude/worktrees` - marked a green `run_tests` stale and named the foreign file. Remembered writes outside every root of the run, or in an excluded or session-state directory, are subtracted; a write the counter cannot attribute still counts. Covered by `StaleNote_WhenEveryDocumentWrittenSinceTheRunStartedLiesOutsideItsRoots_IsNull` and `StaleNote_WhenADocumentInsideTheRunsRootChangesBesideOneOutside_CountsAndNamesOnlyTheInsideOne`.
- **Response format: a nested `CLAUDE.md` too long for `additionalContext` arrives whole in the terse call's own result, and a write below one the session saw only in part stays denied.** Claude Code moves a hook's `additionalContext` past 10 000 characters to a file and shows a 2 KB preview, so the old 8 000-character budget sent most real folder rules as a `read it now` pointer - one session got that pointer twice for a 34 555-character `UnitTests/CLAUDE.md`, read neither and broke its test-class layout rule, and the pointer counted the file as seen, so the write gate let the tests through. Rules over 10 000 characters are now appended to the call's result as one more text block through `updatedToolOutput`, up to 45 000 characters together with the result (Claude Code 2.1.280 was measured to deliver a 49 000-character result and a 46 000-character denial inline and to move a 95 000-character result to a file); a rule that does not fit this call waits for the next call below it and is named in a closing `N more folder rule file(s) did not fit here` line, and a denial carries the rules whole - its closing says `it will not be stopped twice` only when every rule it carries arrived whole, and `it is stopped again until every rule below has arrived whole or been read` otherwise. A file too large even for that arrives as its opening lines and a `You MUST read the rest of <file> ... read_text path=... startLine=N` line, a call whose result is not a content array still gets the headings-and-rule-lines digest, and either way the rule is recorded `.partial`, so every terse write below it is denied, with its text, until a denial carries it whole or the session `read_text`s that `CLAUDE.md` as text (`verbose=true`, a line range or `tail` - a section map, `headings`, `section`, `columns` or `ref` read does not count), and a denial that cannot be written puts the `.partial` back. Covered by `PostToolUse_ForRulesOverTheContextCap_AppendsThemWholeToTheToolResult`, `PreToolUse_ForAWriteBelowRulesAReadOnlyDigested_DeniesItWithTheWholeRulesOnce`, `PostToolUse_ForRulesThatOverflowOneToolResult_DefersTheRestAndTheWriteGateCarriesThem`, `PreToolUse_ForAWriteBelowARuleLargerThanAToolResult_KeepsDenyingUntilTheRuleFileIsRead`, `PostToolUse_ForAReadTextOfTheRuleFileThatReturnsOnlyItsSectionMap_KeepsTheWriteDenied`, `PreToolUse_ForASiblingWriteBelowARuleSeenOnlyAsADigest_DeniesItWithTheRulesUntilTheBatchEnds`, `PostToolUse_ForRulesBesideAToolResultTooLargeToShareItsRoom_DigestsThemIntoContextAndKeepsTheWriteDenied`, `RunAsync_WhenAWholeDenialCannotBeWritten_KeepsTheDigestedRulePartialSoTheNextWriteIsStillDenied`, `PostToolUse_ForRulesOverTheHookBudget_InlinesTheirHeadingsAndBindingLinesBesideThePointer` and `GuardFolderRules_AppendsANestedClaudeMdOverTheContextCapWholeToTheToolResult`.
- **`run_tests tests=[...]` names an entry that ran nothing.** An entry matching no result answers `WARNING tests= entry N '<name>' ran 0 tests` with the hint that an `[Explicit]` or ignored test runs only when selected alone, instead of a silent `total=1`. Covered by `RunTests_WithSeveralTestsOneOfWhichRanNothing_NamesTheEntryThatRanNothing`.
- **`noBuild=true` warns when the binary is older than its sources.** `run_tests` and `rerun_failed` name the project and its newest changed file - a field report ran a stale binary where a new test class did not exist. It fires only when the project's own binary, or a referenced library's, is older than its own sources, or when the copy of a library beside the test binary is older than the library - a body-only library edit that a build recompiled does not trip it. Covered by `RunTests_WithNoBuildAfterASourceChangedSinceTheBuild_WarnsThatTheBinaryIsStaleAndNamesTheFile` and `RunTests_WithNoBuildAfterABuildThatOnlyRecompiledAReferencedLibrary_WarnsOnlyOnceThatLibraryIsUnbuilt`.
- **Response format: `build` and `run_tests` verdicts carry `warnings=N (M in changed files)` when N > 0**, so a count that moved between two runs says whether the change moved it. Covered by `BuildAndRunTests_WithAWarningInAFileTheTreeChanged_CountItApartFromTheUnchangedOnes` and `Count_OverTrackedAndUntrackedChanges_CountsOnlyTheWarningsInThoseFiles`.
- **A project that times out inside a concurrent batch gets a remedy naming `run_tests project="X"`** (or `projects=[...] parallel=1` when several did) - one passed alone after timing out beside others. Covered by `BatchRetry_ForOneProjectThatTimedOutInsideAConcurrentBatch_NamesTheCallThatRunsItAlone` and `BatchRetry_ForSeveralProjectsThatTimedOutInsideAConcurrentBatch_NamesTheSerialBatchOfThem`.
- **Response format: `baseRef=` never folds a compile error away.** `get_diagnostics`, `analyze` and `gate` list an error on a line the working tree did not change, with a note that it is usually a consumer the change broke - a deleted interface's stale references answered `0 errors`. Diagnostics with no source position (`CS1705` at `-:1:1`) are counted on one line naming their ids, and how many of them are errors, instead of being listed on every run; `gate` still counts such an error as remaining, so it never answers `clean` over a tree that does not compile. A diagnostic on an additional file (`PublicAPI.Unshipped.txt`) is placed by that file's own changed lines. Covered by `GetDiagnostics_WithBaseRef_StillListsAnErrorOnALineTheTreeDidNotChange`, `Split_ForADiagnosticWithNoSourcePosition_CountsItApartAndNamesItsId` and `Split_ForAnAdditionalFileDiagnosticOnAChangedLine_KeepsIt`.
- **A project the solution maps to another Configuration|Platform gets that configuration's warning severities (I789).** `TreatWarningsAsErrors`, `WarningsAsErrors`, `WarningsNotAsErrors` and `NoWarn` are re-read at the mapped configuration, so `get_diagnostics` and every edit's `errors=` match `build` - `CS4014` answered as an error the build reports as a warning. `DefineConstants` still follows the loaded configuration, and a `.slnf` or `.csproj` load reads no mapping. Covered by `GetDiagnosticsAndEdits_OverAProjectLoadedAtAnotherConfiguration_ReportTheSeverityTheSolutionBuildsItWith`.
- **`delete_symbol symbolIds=` over a file two compilations share (multi-target, or a member under `#if`) trims it once and lists it once.** The batch edited each compilation's copy separately, so Roslyn merged them into `<<<<<<< TODO: Unmerged change` markers, the `#if` member survived, and the file was listed twice. Covered by `DeleteSymbol_OfTwoMembersOneDeclaredForOneTargetFrameworkOnly_RemovesBothAndListsTheFileOnce`.
- **Response format: `resx_remove` and `resx_usages` count a reference only through the resource class.** A namespace segment or an unrelated type's member named like the key (`...Connection.CreateAccount`) no longer blocks the remove, and `designerStale=true` is printed only while the designer still declares the key's accessor. The resource class is matched by the name the generator emits too - Errors_Messages for `Errors.Messages.resx`, _class for a keyword key. Covered by `ResxRemove_ForAKeyOnlyANamespaceAndAnUnrelatedPropertyShare_IsNotRefusedAndReportsNoStaleDesigner`, `ResxRemove_OfAKeyTheDesignerStillDeclares_ReportsTheDesignerStale`, `Textual_IgnoresANamespaceSegmentAndAMemberOfATypeThatIsNoResourceClass`, `Textual_FindsAMemberAccessThroughTheGeneratedClassOfADottedFamily` and `ResxIdentifier_From_SanitizesANameTheWayTheResourceGeneratorDoes`.
- **`edit_text edits=` holding a `replaceAll` entry applies the entries in the order given**, instead of sorting by first match so a later `replaceAll` rewrote an earlier anchor (`matched 0 times`). An `oldText` starting with the byte order mark now matches, and the file keeps its BOM. Covered by `EditText_WithAReplaceAllListedAfterAnAnchoredEntry_AppliesTheEntriesInTheOrderGiven` and `EditText_WithAnOldTextThatStartsWithTheByteOrderMark_MatchesTheFileStartAndKeepsTheMark`.
- **`cleanup` and `gate` removing a file's first `using` keep the file header and its directives and leave no blank first line.** A leading comment or `#nullable enable` went with the directive. Covered by `RemoveUnusedUsings_OfTheFilesFirstDirective_KeepsItsHeaderAndLeavesNoBlankFirstLine`.
- **Every container `search_text` and `search_regex containers=true` print resolves in `get_symbol_source`.** `Type.Type` addresses the constructor, `Type.operator +` the operator, `Type.~Type` the finalizer, and `Type.Member` an explicit interface implementation. Covered by `GetSymbolSource_ForEveryContainerASearchHitNames_ResolvesThatDeclaration`.
- **Response format: a `SymbolNotFound` member list says how much it shows and ranks nearest first** - `members of 'T' (5 of 23, nearest first): ...` - and includes explicit implementations. Covered by `GetSymbolSource_ForAMemberTheTypeDoesNotDeclare_ListsTheNearestMembersFirstAndSaysHowManyItShows`.
- **Response format: `search_symbols queries=` with `path=` names each query that fell back** - `NOTE qN '<query>': path= declared no match - the whole solution was searched`. Covered by `SearchSymbols_WithQueriesAndAPathThatDeclaresOnlySomeOfThem_SaysWhichQueryFellBack`.
- **Security: a `baseRef=`, `commit=` or `ref=` that starts with `-` is never read by git as an option.** `history commit="--output=<path>"`, and the same value as `diff_text`/`changed_files` `baseRef=`, made git write that file from a tool marked read-only. Every caller-supplied revision now follows `--end-of-options` - `changed_files`, `diff_symbols`, `diff_text`, `history`, `read_text`/`get_file_outline`/`get_symbol_source ref=`, `write_text ref=` and `stage=true ref=`, and the `baseRef=` of `analyze`, `gate` and `get_diagnostics` - so such a value is a bad revision, not a flag. Covered by `GitBackedTools_GivenARefThatLooksLikeAnOption_WriteNoFileItNames`.
- **`history commit=<rev>` answers only that commit.** It ran `git show <rev> HEAD`, so any commit but `HEAD` came back with `HEAD`'s files too - the route the guard now gives `git log -1 --stat <rev>`. Covered by `History_WithACommitOtherThanHead_AnswersOnlyThatCommit`.
- **A `DocumentNotFound` remedy never names a declaring file that is no longer on disk.** After a file vanished, the steer still said the type was declared at that path. Covered by `ReadText_OfAPathNamedAfterATypeWhoseFileLeftTheDisk_NeverNamesTheVanishedFileAsTheDeclaration`.
- **Pinned: `write_text` never touches the git index.** A field report saw created files staged `A` and ghost entries after a delete; no terse path runs `git add`, `-N` or `update-index`, and the create-then-delete cycle leaves `ls-files --stage` empty. Covered by `WriteText_CreatingThenDeletingACsFile_NeverStagesAnythingInTheGitIndex`.
- **Response format: `write_text` no longer reports a re-signed method, or a `ref=` restore, as dropped declarations (I785, I799).** A method that only gained a parameter answered `WARNING this overwrite drops 1 declaration(s)`, which an agent had to disprove by reading the diff; a removed signature now counts as re-signed when its type still declares at least as many new members of that name, and a name whose overload count fell keeps every removed overload in the warning. `write_text ref=` writes back exactly the content the agent asked for, so it prints no drop warning at all. Covered by `WriteText_GivingAMethodATrailingOptionalParameter_ReportsNoDroppedDeclaration`, `WriteText_RestoringACSharpFileFromARef_DoesNotWarnAboutTheDeclarationsTheRestoreRemoves`, `Warning_ForAMethodThatGainedATrailingOptionalParameter_IsNull`, `Warning_ForTwoOverloadsCollapsedIntoOneNewSignature_NamesBothRemovedOverloads` and `Warning_ForAMemberRemovedBesideAnotherReSigned_NamesOnlyTheRemovedOne`.
- **Response format: `rerun_failed` remembers failures per solution, so another workspace's run no longer erases them (I794).** The memory was one slot for the whole server, so a `run_tests` in another workspace - a sibling fork's worktree - replaced it and the red run's own `rerun_failed` answered `no failing test is remembered`. Failures are kept per solution path, up to 16 solutions, and the refusal names the solutions that do hold failures. Covered by `Remember_ARunInAnotherSolution_KeepsTheFirstSolutionsFailuresForItsRerun`, `Elsewhere_ForASolutionWithNothingRemembered_NamesTheSolutionsThatHoldFailures` and `Remember_MoreSolutionsThanTheCap_ForgetsTheOldestOnly`.
- **`build` starts its two git processes only when the one-line answer will print `(M in changed files)` (I804)**, and `build` and `run_tests` parse the build output once instead of two or three times. A verbose, failed or undrained build no longer spawns `git diff`/`git ls-files` for a split it drops. Covered by `IsQuietBuild_OnlyForAGreenDrainedRunThatIsNotVerbose`.
- **`noBuild=true` checks only the run's test projects, or its `project=`, and their dependencies for a stale binary, off the request thread (I805).** Every document of every project was statted synchronously before the result was filtered to the projects the run executes. Covered by `Detect_WithRoots_ReportsOnlyThoseProjectsAndTheirDependencyClosure`.
- **Response format: a `tests=` entry is no longer reported `ran 0 tests - check the name` when a project of the run timed out, hung or produced no results (I806)**; the stop line that names the project is the answer. Covered by `EntryNote_ForAnEntryThatRanNothingInARunThatStopped_LeavesTheCauseToTheStopLine`.
- **`delete_symbol` keeps the `#if` of a member it removes from inside an `#if`/`#endif` pair (I798).** The single-member path and the one-file `symbolIds=` path removed the member with all its trivia, so the `#if` above it went and the `#endif` below stayed unmatched. Both now keep every directive the removal would leave unbalanced, as the multi-target path already did. Covered by `DeleteSymbol_OfAMemberGuardedByIf_KeepsTheIfBesideItsEndif`.
- **A rejected `read_text` call shows the shape `ranges=` takes (I810).** Sending `ranges` entries as `{path,startLine,endLine}` answered `InvalidArgument` with the accepted parameter names but not the element shape. Every rejected `read_text` remedy now ends `example: read_text path="src/App/Order.cs" ranges=["42","101-102"]`. Covered by `ReadText_WithRangesSentAsObjects_AnswersARemedyCarryingTheWorkedRangesExample`.
- **Two E2E tests no longer depend on run order (I800).** `WorkspaceStatus_PricesRunTestsWriteTextAndEditText_WithHeadroomUnderTheSchemaCap` lists the tools itself before reading the per-tool prices, which only exist after a `tools/list`. `GetSymbolSource_OnACompactType_CostsLessThanTheSteerItReplaces` drops the once-per-load `compilations=realized` line before comparing.
- **Response format: the `baseRef=` description of `diff_text` and `diff_symbols` says an empty value compares the working tree against `HEAD` (I797).** It said the INDEX, and that a fully staged change set reads nothing; both tools have always passed `HEAD`, as `changed_files` does, so a staged change still reads. Covered by `DiffTextAndDiffSymbols_WithNoBaseRef_StillReadAFullyStagedChange` and `DiffTextAndDiffSymbols_DescribeAnEmptyBaseRefAsTheWorkingTreeAgainstHead`.
- **A write sibling of the read that injected a folder's `CLAUDE.md` is denied until the batch ends (I786).** The `PostToolUse` injection claimed its rules without holding them, so a terse write in the same batch - whose hook ran after the read's - counted the rules as seen and was allowed before the model had read them. The injection now holds its claims the way a denial does, and the `PostToolBatch` settle lifts both. Covered by `PreToolUse_ForAWriteSiblingOfTheReadThatInjectedTheRules_DeniesItWithTheRulesUntilTheBatchEnds` and `GuardFolderRules_InjectsANestedClaudeMdAfterATerseRead_AndDoesNotStopAWriteBelowIt`.
- **The edit-time code policy counts findings per rule, file and member instead of testing membership (I790)**: a new overload that breaks a rule beside an overload that already broke it is now charged (it was silently passed), while widening a member that already violated, such as one more optional parameter on a 6-parameter method, is still not charged. Covered by `ApplyAsync_ForANewOverloadThatViolatesBesideAPreExistingViolator_ChargesTheNewOverload`, `Introduced_ForASignatureWidenedOnAMemberThatAlreadyViolated_ChargesNothing`, `Introduced_ForANewOverloadThatViolatesBesideAnExistingViolator_ChargesTheNewOverloadOnly` and `Introduced_ForTwoViolatingOverloadsWidenedTogether_ChargesNeither`.
- **Response format: `add_member` lands a field nothing uses yet instead of rolling it back (I787).** Under `TreatWarningsAsErrors` the field half of a fields-then-user change was rejected as `CS0169 never used`, because its only user arrived in the next call, and cost a `retryWith ... allowErrors=true` replay. When a new error of an `add_member` edit is `CS0169`, `CS0414` or `CS0649` on a field that same edit declares, the answer carries `PENDING n field(s) this edit adds that nothing uses yet; the edit was applied, not rolled back`, the diagnostics, and a remedy to add the user next. Any other new error still rolls the whole edit back. Covered by `AddMember_OfAFieldNothingUsesYetUnderWarningsAsErrors_LandsPendingAndItsUserLandsInTheNextCall`.
- **Response format: `load_workspace` names the projects that were never restored (I795).** A project with no `obj/project.assets.json` (SDK-style only; a legacy project never has one) is listed as `restore=missing in N project(s): A.csproj - ... build once, then load_workspace reload=true`, and a compile-gated rollback whose new errors are all `CS0246`/`CS0234`/`CS0103` in such a project names it the same way. Covered by `LoadWorkspace_OnAProjectNeverRestored_NamesItAndSaysToBuildThenReload`, `LoadWorkspace_OnARestoredProject_SaysNothingAboutRestore` and `Find_NamesOnlyTheProjectThePredicateCallsUnrestored`.
- **Response format: an edit that writes an invisible character says where (I808).** Every C# writer through the compile gate adds `NOTE invisible U+FEFF written at <path>:<line> - the payload carried the character itself; ...` when the change adds a U+FEFF, U+200B, U+200C, U+200D, U+2060 or U+00AD the replaced text did not hold. terse never decodes an escape: one that arrived as the character was decoded by the client's JSON, and the note says to escape the backslash once more. Covered by `EditText_WhosePayloadWritesAnInvisibleCharacter_SaysWhereAndAnEscapeLandsVerbatim`.
- **`changed_files` replays an unchanged listing inside a linked git worktree (I793).** A `.git` FILE (`gitdir: ...`) left the repeat memo with no git stamp, so every repeat in an agent worktree re-ran git; the stamp now reads the worktree's own `index` and `HEAD`, and the branch ref and `packed-refs` from its `commondir`. Covered by `ChangedFiles_InALinkedWorktreeRepeatedWithNoEventInBetween_ReplaysTheListingAsUnchanged`, `ChangedFiles_InALinkedWorktree_IsNotReplayedAfterItsBranchMovesInTheCommonDirectory` and `GitLayoutAsync_ForALinkedWorktreesGitFile_ResolvesItsOwnDirectoryAndTheCommonOne`.
- **The guard never strips a trailing `tree -o` from an `&&` chain, and runs a git read whose `--output=` names a file outside the source (I791).** `git add x && tree -o listing.txt` ran `git add x` and reported the `tree` link as a stripped read although it writes a file; it is now denied whole. `git diff --output=x.patch` was denied though no tool writes that file; like a stdout redirect, it now runs unless the file is .NET source in the tree. Covered by `Guard_ForAnAndChainEndingInATreeThatWritesAFile_IsNeverRewrittenAsATrailingRead`, `Guard_ForAnAndChainEndingInAPlainTree_StillRunsWithoutIt`, `Inspect_ForAGitReadWritingItsOutputOptionToAFileOutsideTheSource_AllowsIt` and `Inspect_ForAGitReadWritingItsOutputOptionIntoTheSource_StillDeniesIt`.
- **The guard allows `ls`, `dir`, `tree` and `wc -c` of an operand only a path-free `$(...)` can name (I809).** `ls "$(dirname "$(which claude)")"` was denied as inside the .NET tree. A metadata read whose every operand is such a substitution is no longer presumed in the tree; `cat`, `wc -l`, a substitution naming a path, a plain operand beside it and an unset `$VAR` still deny. Covered by `Inspect_ForAMetadataReadOfAnOperandOnlyTheShellCanExpand_AllowsIt` and `Inspect_ForAnUnexpandedOperandThatIsNoMetadataReadOrBesideAPlainOne_StillDeniesIt`.
- **The guard denies a shell edit of .NET source and routes it to a write tool (I815).** `perl -i`/`-pi`, `tee`, and a `python`/`python3`/`py -c` or `node -e` script naming a .NET file in the tree were allowed, so the edit skipped the compile gate and `undo_last_change`; they now answer `edit_text path=... force=true edits=[...]`, or `write_text ... force=true` for a `tee` without `-a`. `sed -i` of a `.cs` file now names `edit_text` instead of `get_file_outline`. `sed --in-place=.bak` routes the same way. `python script.py`, a script that names no source or only reads it, and a `tee` into a file outside the tree still run; `patch` and `git apply` stay allowed, because no tool applies a patch. Covered by `Inspect_ForAShellEditOfInTreeDotNetSource_DeniesItAndRoutesToAWriteTool`, `Inspect_ForAnInPlaceSedOfACSharpFile_RoutesToEditTextNotARead`, `Inspect_ForATeeThatOverwritesInTreeSource_RoutesToWriteText`, `Inspect_ForAShellCommandThatEditsNoInTreeDotNetSource_StillAllowsIt` and `Inspect_ForATeeIntoADotNetFileOutsideTheTree_AllowsIt`.
- **Response format: a denied compound command lists a heredoc's body with the segment that opened it, and a redirect after a literal `cd` is judged there (I819).** The re-issue list split a quoted heredoc's body into one `re-issue in Bash` entry per line, and `cd <dir> && cat > x.py <<'EOF'` was judged in the session directory, so a target outside the tree was denied and one inside was named `write_text path="x.py"`. A literal `cd` is now followed across a quoted, terminated heredoc no shell reads, so the target outside the tree runs and the one inside answers its `cd`-resolved path; body lines are still judged. Covered by `Guard_ForAHeredocWriteAfterALiteralCdOutOfTheTree_JudgesTheRedirectThereAndAllowsIt`, `Guard_ForAHeredocWriteAfterALiteralCdIntoTheTree_RoutesToWriteTextWithTheCdResolvedPath` and `Guard_ForADeniedCompoundCarryingAHeredoc_ListsItsBodyWithTheSegmentThatOpenedIt`.
- **Response format: a `write_text` batch refused because a new `.cs` file lacks `force=true` now ends with a `retryWith` token holding every file (I820)**, so the retry is `retryWith=rN force=true` and re-sends nothing; a single-file refusal's note now names `force=true` instead of only a corrected path, and the `[Description]` says up front that a new `.cs` file needs `force=true`. Covered by `WriteText_ForABatchOfNewCSharpFilesWithoutForce_HoldsTheBatchSoTheRetryIsTheTokenPlusForce` and `Carried_ForABatchRefusedOnlyForWantingForce_EndsWithATokenHoldingEveryFile`.
- **`write_text` lands a forced write outside every workspace root while no workspace is loaded (I811)**, as `read_text` already reads one, instead of answering `WorkspaceNotLoaded` until an unrelated workspace is loaded. Covered by `WriteText_WithNoWorkspaceLoaded_LandsAForcedWriteOutsideEveryRootAsReadTextReadsOne`.
- **`write_text` and `edit_text` on a file a multi-target project compiles set the new text on every target framework's document (I796)**, as `delete_symbol symbolIds=` already trims it, so a member added under `#if NET10_0_OR_GREATER` resolves without a reload. Covered by `WriteText_AddingCodeForEachTargetFrameworkApart_IsVisibleToEveryCompilationWithoutAReload` and `EditText_AddingCodeForEachTargetFrameworkApart_IsVisibleToEveryCompilationWithoutAReload`.

### Added

- **`search_text` names the file tools for a zero-hit query shaped like a file name** - `NOTE '<q>' looks like a file name - find_files name="<file>" finds the file, glob= searches inside it`, tagged `qN` in a batch. Covered by `SearchText_ForAnAbsentQueryShapedLikeAFileName_NamesTheFileTools` and `SearchText_ForAnAbsentQueryThatIsNoFileName_AddsNoFileHint`.
- **`write_text stage=true` writes `content=` to the git index only, as `git add` would stage it, and `stage=true ref=<ref>` resets that path's index entry; the working tree is never touched.** A partial commit no longer needs `git hash-object -w` plus `git update-index --cacheinfo` by hand, and the staged content keeps its BOM and final-newline state exactly as sent. It runs the clean filters and end-of-line conversion `git add` runs, keeps an existing file mode, addresses the path inside a solution that sits below the repository root, treats it as a literal path rather than a pathspec, and is refused beside `delete=`, `files=` or `retryWith=`. Covered by `WriteText_WithStage_WritesTheIndexEntryOfThePathInsideTheSolutionAndLeavesTheWorkingTreeAlone`, `WriteText_WithStage_StagesTheContentAsGitAddWouldUnderTheRepositoriesEolSettings`, `WriteText_WithStageOnAPathCarryingAGlob_StagesThatLiteralPathOnly`, `WriteText_WithStageAndRefHead_ResetsTheIndexEntryItStaged`, `WriteText_WithStageOnAPathNotOnDisk_AddsItToTheIndexOnlyAndRefHeadRemovesItAgain` and `WriteText_WithStageBesideDelete_IsRefusedNamingWhatStageTakes`.
- **`changed_files paths=` lists up to 10 paths or pathspecs in one answer, OR-ed (I788).** Only a one-entry list bound, through an alias to `path=`; the alias is gone and the list reaches the tracked diff, the untracked listing, the fold (an untracked directory folds below the `paths=` entry that holds it), the empty-scope warning, the repeat memo and the `next: diff_symbols` steer, which names one `path=` per entry. Covered by `ChangedFiles_WithPaths_ListsEveryPathspecOrEdAndFoldsEachUntrackedDirectoryBelowItsOwnScope`, `ChangedFiles_WithTrackedTrueAndOnePaths_BindsInsteadOfRefusing` and `Apply_LeavesChangedFilesPathsForTheToolThatDeclaresIt`.
- **`workspace_status guards=[...]` judges up to 10 shell commands against the guard in ONE call (I818).** One `ALLOWED`/`DENIED` line per command, in input order, with the replacing call and any rewrite on the same line; `verbose=true` adds each reason, `guard=` combines and is judged first, a blank or eleventh entry is refused by name, and nothing is executed. Two consecutive `guard=` probes now carry the repeat steer naming the `guards=[...]` batch, and two plain status calls carry none. Covered by `WorkspaceStatus_WithGuards_JudgesEveryCommandInOneCallOneLineEachInInputOrder` and `Steer_ForTwoGuardProbes_NamesTheGuardsBatch_AndForTwoPlainStatusCalls_SaysNothing`.

### Changed

- **Idle compilations are released after 60 minutes, not 15, and `.terse.json` can set it (`workspace.idleMinutes`) - server-wide, read from the directory the server starts in like every `.terse.json` server setting, not from the loaded workspace (I807).** Review loops with human pauses paid 8-167 s re-realizing compilations after about 17 minutes idle. Precedence is `--idle-minutes`, `TERSE_IDLE_MINUTES`, `.terse.json` `{"workspace":{"idleMinutes":N}}` (nearer file wins), then 60; `0` still keeps them, and the memory-pressure release past 60 % of available memory is unchanged. Response format: the `again - drop #N` note and `load_workspace`'s idle line name all three settings. Covered by `Resolve_PrefersTheEnvironmentOverTheConfiguredValue`, `ConfiguredAsync_OverAChain_LetsTheNearerFileWin` and `LoadWorkspace_WhileCompilationsAreCold_SaysHowLongTheyAreKept`.
- **Response format: `changed_files` lists an untracked file as `+N -0` instead of `+? -?`**; a binary file, one over 8 MB and a fold row keep `+? -?`. `diff_text` with `path=`/`paths=` answers each untracked file in scope as an all-added new-file hunk instead of nothing, at most 100 files and 4 MB of them, naming how many it left out. A file another process holds open is still counted and shown, and one that cannot be read says so instead of claiming it is too large. Covered by `ChangedFiles_ForUntrackedFiles_CountsEveryLineAsAddedAndKeepsABinaryFileUncounted`, `DiffText_ForAnUntrackedFileItNames_AnswersItAsAllAddedLines`, `ChangedFilesAndDiffText_ForAnUntrackedFileAnotherProcessHoldsOpenForWriting_StillCountAndShowIt` and `DiffText_OverMoreUntrackedFilesThanItsBudget_ShowsTheBudgetAndCountsTheRest`.
- **Response format: a `write_text` overwrite keeps the file's final newline, in the file's own line ending, unless `.editorconfig` `insert_final_newline` says otherwise, folds a leading U+FEFF into an existing BOM, and says so** - `NOTE final newline added|removed ...` or `NOTE byte order mark added`, path-prefixed in a `files=` batch. An overwrite used to add a final newline the file never had, and a content opening with U+FEFF over a BOM file wrote two. A new file is written exactly as sent. Covered by `WriteText_OverAnExistingFile_KeepsItsFinalNewlineUnlessTheEditorconfigSaysOtherwiseAndSaysWhenItChangedTheContent`, `WriteText_WithSeveralFiles_WritesThemAllAndAnswersOneLinePerFile`, `WriteText_WithContentOpeningWithAByteOrderMark_WritesExactlyOneAndSaysWhenItAddedOne` and `WriteText_AFilesBatchOverAFileWithNoFinalNewline_KeepsItAndNamesTheFileInTheNote`.
- **The guard judges a path under an exported variable by where it points, routes `wc -c` to `find_files stamps=true`, and denies `git log -1 --stat` as `history commit=`.** An upper-case variable the command never assigns (`$APPDATA`, `${LOCALAPPDATA}`) expands from the environment before the in-tree check, so `ls "$APPDATA/Spotware/Logs"` runs; single-quoted text, a reassigned variable and `$PWD`, `$OLDPWD`, `$_` never expand. `wc -c` on an in-tree file used to route to a whole `read_text`. `git log --stat` over several commits, a path after `--` and `--format=` extraction stay allowed, because `history` cannot answer them in one call. An `&&`, `||` or subshell chain carrying a replaced read before its end is still denied whole: stripping `grep -q TODO README.md` from `grep -q TODO README.md && rm README.md` would turn a guarded `rm` into an unconditional one. Covered by `Inspect_ForAPathUnderAnEnvironmentVariableOutsideTheTree_AllowsTheTextRead`, `Inspect_ForAnEnvironmentVariableThatDoesNotSoundlyExpandOutsideTheTree_StillDeniesTheRead`, `Inspect_ForAVariableTheShellManagesItself_NeverExpandsItFromTheHooksEnvironment`, `Inspect_ForAByteCountOfAnInTreeFile_RoutesToTheFileListingInsteadOfReadingItWhole`, `Inspect_ForAOneCommitLogStat_DeniesItAndRoutesToHistoryCommit` and `Inspect_ForALogShapeHistoryCannotAnswerInOneCall_StillAllowsIt`.
- **Response format: `NOTE queued Nms` splits the wait into the phases that can hold a call (I792).** A field report had `gate` queued ~48 s behind an in-flight `run_tests` and read tools crossing 120 s while a build ran, with only one total to go on. The note now reads `NOTE queued 4200ms before this call ran (load=5ms resolve=1ms sync=4100ms reload=94ms; ran=350ms), while run_tests was in flight on this solution for 38s` - `load` the startup workspace load, `resolve` the registry lookup, `sync` the file-watcher drain, `reload` a workspace reload the drain asked for, and `ran` the call's own work, which is not counted in the queued total or the 2 s threshold. It still appears only when a build or test holds the solution. Covered by `Queued_WhileABuildOrTestRunIsInFlight_NamesItAndItsAge`, `Queued_ForAShortWaitBeforeALongCall_LeavesTheAnswerAloneBecauseTheCallsOwnRunIsNotQueueing`, `Phases_SplitTheWaitAtEveryMark_AndCountTheCallItselfAfterTheLast` and `Unsynced_ForACallThatNeverSyncs_ChargesNothingToSyncOrReload`.

## [0.79.0] - 2026-10-18
### Added

- **`find_files exclude=` and `search_symbols queries=` (I777).** `exclude=` drops what `glob=` or `globs=` selected, as on `search_text`, and is refused beside an archive `root=`. `queries=` searches up to 10 names in one call, every record tagged `q1..qN`, and a symbol several match is one record; `search_symbols query=` is no longer required. Covered by `FindFiles_WithExclude_DropsTheFilesTheGlobCannotLeaveOut`, `SearchSymbols_WithQueries_TagsEveryRecordByTheQueryThatFoundIt`, `SearchSymbols_WithTwoQueriesMatchingOneType_AnswersOneRecordCarryingBothTags` and `SearchSymbols_WithTwoQueries_CostsNoMoreThanTheTwoCallsItReplaces`.
- **`read_text root=`, `changed_files tracked=` and a one-entry `changed_files paths=` bind instead of answering `InvalidArgument` (I777).** `root=` beside a relative `path=` reads the joined path, `tracked=true` is `untracked=false`, and `paths=["src"]` is `path="src"`. A longer `paths=` list, `depth=` and `countOnly=` stay refused. Covered by `Apply_JoinsReadTextsRootOntoARelativePath`, `Apply_KeepsReadTextsRoot_WhenThePathIsAlreadyAbsoluteOrAbsent`, `Apply_BindsChangedFilesTrackedToTheInverseOfUntracked`, Apply_BindsAOneEntryChangedFilesPathsToPath_AndLeavesALongerListForTheRefusal (since replaced, see [0.80.0]), `Apply_OverAProbeJsonObject_JoinsRootAndInvertsTrackedExactlyAsOverTheServerArguments`, `ReadText_WithRootBesideARelativePath_ReadsTheJoinedFile` and `ChangedFiles_WithTrackedTrueAndOnePaths_BindsInsteadOfRefusing`.

### Fixed

- **Response format: `unload_workspace` resolves `path=` the way `workspace=` resolves on every other tool, and a miss lists what is loaded (I773).** A solution file name, stem, worktree name or root directory name now unloads the one workspace it ranks first for, instead of answering `not loaded` while the workspace stays loaded; a fragment of the path is never matched, because the call is destructive, and two workspaces answering to the name still refuse with `InvalidArgument`. A name nothing loaded answers to now answers `not loaded - loaded: <absolute solution paths>` instead of a bare `not loaded`, still without an `ERROR`. Covered by `UnloadWorkspace_ByTheSolutionStemOtherToolsResolve_UnloadsIt` and `UnloadWorkspace_ForAPathFragmentNoNameMatches_UnloadsNothingAndListsTheLoadedSolutions`.
- **`replace_symbol` and `add_member` keep an expression-bodied member's lambda block at the depth it was sent (I771).** The payload's frame used to be taken from its shallowest `{`/`}` line, which on an `=>` member is a nested lambda's brace, so a re-sent `=>` tool method moved every line after its signature 4 columns left with `errors=0` and a whitespace-only diff. The frame now comes from the member's own attribute and modifier lines, then from braces outside any parenthesis or lambda, then from the shallowest line. Covered by `Reindented_ForAnExpressionBodiedMemberWhoseBodyIsALambdaBlock_ReproducesTheFileTextInEitherFrame` and `ReplaceSymbol_WithAnExpressionBodiedMemberWhoseBodyIsALambdaBlock_KeepsTheLambdaOneLevelDeepInEitherFrame`.
- **A sibling write of the same response is denied below unseen folder rules however late its hook starts (I776).** The first denial now also holds the rules it claims (`<marker>.pending` in `~/.terse/folder-rules/<session>/`), every later write of that response below them is denied with the rules while the hold stands, and the `PostToolBatch` hook already installed beside it (`terse guard --post-batch`) lifts the hold once the response's calls have resolved - so the retry in the next response lands and is never stopped twice, with no extra hook process. A hold no batch end lifts expires after 30 s. Before, a sibling whose hook started after another had claimed the rules was allowed without them: CI run 39052303148 allowed 2 of 4 parallel writes on ubuntu and 1 of 4 on macOS. Covered by `PreToolUse_ForASiblingWriteWhoseHookStartsAfterTheDenial_DeniesItWithTheRulesUntilTheBatchEnds`, `PreToolUse_ForParallelWritesBelowUnseenRules_DeniesWithTheRulesAndNeverWithoutThem`, `PostToolBatch_OfAnotherSession_KeepsThisSessionsSiblingWritesDenied`, `PreToolUse_WhenTheBatchEndNeverArrives_StopsHoldingTheRulesAfterTheUnsettledLimit` and `GuardPostBatch_EndsTheResponseSoASiblingWriteIsDeniedAndTheNextResponsesRetryIsNot`.
- **A `notifications/cancelled` for a `run_tests` request id is now pinned to free the solution without `status="cancel"` (I775).** The server already honoured it; the ModelContextProtocol 2.0.0 client does not send one when a `CallToolAsync` token is cancelled, so `run_tests status="cancel"` stays the remedy for a client that sends none. Locked by `RunTests_CancelledByANotificationsCancelledForItsRequestId_FreesTheSolutionWithoutStatusCancel`.
- **Response format: `load_workspace` warns when the solution builds a project at another Configuration|Platform than the workspace loads it at, and `get_diagnostics` notes it (I770).** MSBuildWorkspace evaluates every project at its own default, so a project the solution maps to Release|x64 with `TreatWarningsAsErrors` only under Debug|AnyCPU answered `CS4014 error` while `build` answered a warning. Each such project now gets one `WARNING config-mapping <project> builds as <cfg> under <solution cfg>, loaded as <cfg>` line, read from the .slnx `BuildType`/`Platform` elements or the .sln `ActiveCfg` lines, and `get_diagnostics` gains a `config-mapping N project(s) ...` note. Severities are not changed yet. Covered by `LoadWorkspace_WhenTheSolutionBuildsAProjectAtAnotherConfiguration_WarnsNamingThatProjectOnly`, GetDiagnostics_OverAProjectLoadedAtAnotherConfiguration_NotesThatItsSeveritiesFollowTheLoadedOne (since replaced, see [0.80.0]) and `ClassicRead_WithAnActiveCfgLine_MapsTheProjectByItsGuidAndSlashesItsPath`.
- **Review round: a one-file `write_text retryWith=` honours `ifUnchangedSince=`, and a trailing `git ... --output=<file>` is never stripped as a read.** The one-file replay now runs the same stale-stamp check and landed-write guard as a batch replay, a preview token no longer carries a `usings=` the previewed call ignored, and an `&&` chain ending in a git read that writes a file is denied whole instead of being run without it. Covered by `WriteText_RetryWithAOneFileTokenAndAStaleIfUnchangedSince_IsRefused` and `Guard_ForAnAndChainEndingInAGitReadThatWritesAFile_IsNeverRewrittenAsATrailingRead`.
### Changed

- **A session's advertised tool list only grows (I783).** Once `tools/list` has answered, terse never withdraws a family from it: a load that finds the Razor generator unavailable after the file scan already listed `razor_*`, and an `unload_workspace` of the solution that held the `.xaml`/`.resx` files, no longer send `notifications/tools/list_changed`, whose every delivery re-primed the client's prompt cache (9.33% of next messages against 0.29%). `list_changed` is sent only when a load adds a family the session was not shown, `workspace_status` reports `tools=… hidden` against what the session was listed, and a `.terse.json` `false` still hides its tools. Covered by `UnloadingTheWorkspaceThatHeldMarkup_NeverWithdrawsAToolTheSessionWasShown`, `AnnounceAsync_AfterAListingThatAlreadyShowedEveryFamily_SaysNothing` and `AnnounceAsync_WhenTheServedFamiliesGrowPastWhatWasListed_Announces`.
- **The guard runs an `&&` chain whose replaced links are only a trailing read, minus that read (I780).** `git add x && git commit -m y && git log -1` now runs `git add x && git commit -m y` and names `history maxResults=1`, instead of `NO part of the command ran`. Nothing followed the stripped links, so nothing they gated lost its gate; the reason says to make the named calls only if the command succeeded. A stripped link must be a read (`git status`/`log`/`show`/`diff`, `cat`, `head`, `tail`, `grep`, `rg`, `ls`, ...) with no redirect, the kept part must do more than `echo`/`cd`, and carry no `sleep`. A replaced link before the end, a non-read (`dotnet build`), `sed`/`awk`/`find`, a redirect or a pipe in the suffix still deny whole. Covered by `Guard_ForAnAndChainWhoseReplacedLinksAreOnlyATrailingRead_RunsTheChainWithoutThem`, `Render_ForAnAndChainWithATrailingRead_EmitsTheChainWithoutItAndNamesTheCall`, `Guard_ForAnAndChainWhoseReplacedLinkIsNotOnlyATrailingRead_StillDeniesItWhole`, `Guard_ForAnAndChainCarryingAReplacedLink_DeniesItWholeInsteadOfUngatingTheRest` and `Guard_ForABatchWhoseShapeCannotBeRewrittenSoundly_DeniesItWhole`.
- **The `PostToolBatch` nudge fires on every eligible batch, and its per-id log is opt-in (I779).** The I697 hold-out lifted the multi-call share of the next message by 6.8 and then 6.7 points over two weeks, so `terse guard --post-batch` no longer holds out the odd-hash half of `tool_use` ids and no longer writes `~/.terse/batch-nudge.log` by default; `TERSE_NUDGE_LOG=1` appends `<utc> <tool_use_id> nudged` for a later re-measure. The hook command is unchanged, so no reinstall is needed. Covered by `Classify_ForTheIdTheHoldOutUsedToHoldAndTheOneItNudged_NudgesBoth`, `Decide_ForEveryEligibleToolUseId_NudgesAllOfThem`, `RunAsync_WithTheLogOptedIn_LogsEveryEligibleBatchAndNudgesIt`, `RunAsync_WithoutTheLogOptIn_NudgesAndWritesNoLog` and `Enabled_IsOnOnlyWhenTheOptInVariableIsOne`.
- **`run_tests`, `write_text` and `edit_text` descriptions are about 100 tokens shorter each (I774).** Prose `SKILL.md` already teaches (the batch, detach, move and overwrite details) left the descriptions, so `run_tests` prices about 902 of the 1024-token schema cap instead of 1022, `write_text` about 924 instead of 1019 and `edit_text` about 909 instead of 1020. Pinned by `WorkspaceStatus_PricesRunTestsWriteTextAndEditText_WithHeadroomUnderTheSchemaCap`.
- **`edit_text edits=` takes up to 25 entries for one file, and `write_text files=` up to 25 files (I782).** The separate 10-per-file cap is gone: entries sharing a path still apply in order as one write, under the 25-entry call cap, and a `files=` batch writes up to 25 files under its one compile gate. 26 still answer `at most 25`. Covered by `EditText_WithElevenEntriesForOneFile_AppliesThemAsOneWriteInsteadOfRefusing`, `EditText_WithMoreEntriesThanOneCallTakes_IsRefusedByName` and `WriteText_WithElevenFiles_WritesThemUnderOneGateAndRefusesTwentySix`.
- **Response format: a dry run that would land holds its payload under a `retryWith` token (I772).** `write_text dryRun=true` - one file or a `files=` batch - now ends `retryWith=rN applies this preview`, and `write_text retryWith=rN` writes what was previewed without re-sending it. A `files=` rollback holds its batch the same way, with `usings=` added to each held `.cs` file. Covered by `WriteText_ADryRunOfABatchThatWouldLand_HoldsItSoTheTokenAppliesThePreview`, `WriteText_ADryRunOfOneFileThatWouldLand_HoldsItSoTheTokenAppliesThePreview`, `WriteText_ADryRunThatWouldBeRolledBack_HoldsNoToken` and `WriteTextBatch_RolledBackOnAMissingImport_HoldsTheBatchSoTheRetryIsATokenAndAUsing`.
- **`edit_text` holds a compile-gated rollback under a `retryWith` token and takes `usings=` (I784).** `edit_text retryWith=rN usings=[...]` re-applies the held edits to the file as it is now and adds the namespaces in the same gate; an anchor miss still holds nothing. A `write_text` rollback's remedy names the token, and an expired or never-issued token now says which tool issued it, or that this server process never did, instead of `names no held rejection`; 16 rejections are held, up from 8. Covered by `EditText_RolledBackOnAMissingImport_HoldsTheEditSoTheRetryIsATokenAndAUsing`, `EditText_AnAnchorMiss_HoldsNoRetryToken`, `Origin_OfATokenPushedOutOfTheHeldWindow_StillNamesTheToolThatIssuedIt`, `Origin_OfATokenThisProcessNeverIssued_SaysSo`, `ARollback_NamesARetryTokenThatHoldsTheRejectedDeclaration` and `WriteText_RolledBack_OffersNoSymbolBatchItCannotSend`.
- **Response format: a `.cs` file a project compiles no longer needs `force=true` on `edit_text` or `write_text` (I781).** The edit goes through the same compile gate a forced one did and appends one `NOTE` naming `replace_symbol_body`/`add_member` as the cheaper route; creating a new `.cs` file, editing one no project compiles, and deleting one still need `force=true`. Covered by `EditText_OnACsFileAProjectCompiles_AppliesWithoutForceThroughTheCompileGate`, `EditText_OnACsFileNoProjectCompiles_IsStillRefusedWithoutForce`, `EditText_WithoutForceOnACompiledFile_LandsAndNamesTheCheaperSymbolRoute`, `WriteText_OnACsFileAProjectCompiles_IsCompileGatedWithoutForce` and `WriteText_ANewCsFile_IsStillRefusedWithoutForce`.

## [0.78.0] - 2026-10-17
### Added

- **`TERSE_FOLDER_RULES=0` opts out of the folder-rules hook (I769).** `terse install --guard` and the asset refresh `terse serve` runs at startup no longer register `terse guard --folder-rules` when it is set, so a deleted entry is not written back (`Guarded_WithFolderRulesOff_DropsTheFolderRulesHooksKeepsTheGuardAndStaysCurrent`).

### Changed

- **Response format: `get_symbol_source` on an overloaded name answers every overload instead of `AmbiguousSymbol` (I766).** When every candidate is an overload of one name in one containing type and there are at most 5, a single-id read answers `N overloads` followed by an `overload <id>` line, the location and the source for each, and a `symbolIds=` entry answers them the same way instead of `NOT_RESOLVED`. A name spanning several types, a documentation id found in several projects, more than 5 overloads and every edit tool still refuse. Covered by `GetSymbolSource_ForAnOverloadedNameWithNoParameterList_AnswersEveryOverloadInOneCall`, `GetSymbolSource_ForTwoEmptySlotsMatchingTwoOverloads_AnswersBothUnderTheirOwnIds`, `GetSymbolSource_WithAnOverloadedNameInABatch_AnswersItsOverloadsInsteadOfNotResolved`, `GetSymbolSource_ForANameDeclaredByDifferentTypes_StillRefuses` and `ReplaceSymbolBody_ForAnOverloadedName_StillRefusesWhereTheReadAnswers`.
- **Response format: the edit schema trailer is tagged `HEURISTIC` and prices only terse's own tools on the running server's frame (I759).** A gated `[McpServerTool]` edit now ends `  schema <tool>=N tokens HEURISTIC (cap 1024, left=M)` in terse's own project (assembly name `terse`) and `  schema <tool>=N tokens HEURISTIC` anywhere else, priced on the 40+40-per-parameter heuristic with no cap clause - a third-party tool named `build` is no longer priced on terse's `build`. Covered by `TrailerAsync_ForAToolOutsideTheRunningServersProject_IgnoresItsSameNamedFrameAndExampleAndDropsTheCap`, `Trailer_ForAToolWhoseDescriptionChanged_PricesItOnTheInstalledFrameAgainstTheCap_AndSkipsTheUnchangedOne`, `Observe_PublishesTheInstalledFrameThatTheEditTrailerPricesAgainst` and `EditText_ForcedOnAToolDescriptionOutsideTheRunningServer_EndsItsSuccessLineWithAHeuristicEstimateAndNoCap`.
- **`terse guard` answers its hooks without building the command line (I762).** The three exact hook shapes (`guard`, `guard --post-batch`, `guard --folder-rules`, and both flags together) are dispatched before System.CommandLine is constructed; every other shape, such as `--help` or an unknown flag, still goes through the command line unchanged, with the same exit codes and `Unhandled exception:` line. Measured on Windows, Release: `guard --folder-rules` median 128 -> 110 ms, System.CommandLine methods JITted per hook call 194 -> 0. Pinned by `Route_ForEveryShapeOfTheTwoHookFlags_PicksTheHookTheCommandLineActionPicks` and `Guard_WithAnUnknownFlag_IsStillRejectedByTheCommandLine`.

### Fixed

- **Two preload unit tests no longer race the E2E assembly over the shared fixture (I758).** `ToolContextTests.ReadsAndListings_WhileThePreloadIsRunning_AnswerWithoutWaitingAndAsTheLoadedWorkspaceWould` and `ToolContextTests.ReadText_OfAnAbsoluteCsPathWhileThePreloadIsRunning_AnswersTheOutlineTheLoadedWorkspaceWould` now load a private committed copy (`TemporarySolution.CreateRepositoryAsync`) instead of `fixtures/FixtureSolution`, which the E2E assembly edits while `dotnet test TerseSharp.slnx` runs both assemblies in parallel.
- **A home-relative read beside a stream redirect is locked as allowed (I756).** `TOKEN=$(cat ~/notes.txt 2>/dev/null)` and its `2>&1`, `>/dev/null`, `&>/dev/null` and top-level `2>nul` twins were denied by 0.75.1 and are allowed since I741 (0.76.0); `Inspect_ForAHomeRelativeOperandBesideAStreamRedirect_AllowsItLikeTheBareRead` keeps them allowed, and `Inspect_ForAnInTreeOperandBesideASinkRedirectOrAnEditScript_StillDeniesItAndNeverRoutesToTheRedirect` gains the in-tree `TOKEN=$(cat README.md 2>/dev/null)` case.
- **`write_text files=[...]` with `force=true` no longer writes an entry into another loaded workspace (I765).** The single write already refused a path a different loaded workspace owns; the batch anchored on its first entry and let a second workspace's path through ungated. It now answers the same refusal before anything is written (`WriteText_AFilesBatchWithForce_RefusesAnEntryInsideAnotherLoadedWorkspaceAndWritesNothing`), and the single-write check releases the workspace lease it takes. The `write_text` and `force` descriptions now say what has held since the batch learned it: `force=true` lands every `files=` entry outside every root, not only a single write.
- **`WriteText_WithAPerEntryForce_LandsACSharpEntryBesideAMarkdownOneAndNamesEveryUnforcedPath` retries a `Transient` build-host answer (I767)**, like its unresolved-name sibling.
- **`ExternalCreate_ThenSearchSymbols_FindsTheNewType` reports its own evidence when it fails (I760)** - the outline answer and `workspace_status verbose=true` - so the next `0 symbols` red names its cause instead of needing a rerun.
- **The folder-rules hook closes the six NITs from the I761 review (I769).** A `dryRun=true` write is no longer denied below unseen rules (`PreToolUse_ForADryRunWriteBelowUnseenRules_AllowsItAndTheRealWriteIsStillDenied`, `GuardFolderRules_AllowsADryRunWriteBelowUnseenRules_AndStillDeniesTheRealOne`); one locked stale session folder no longer aborts the 7-day prune (`PostToolUse_WhenOneStaleSessionIsLocked_StillPrunesTheOtherStaleSessions`); a directory `path=` now injects that directory's own `CLAUDE.md` (`PostToolUse_ForADirectoryPath_InjectsThatDirectorysOwnRulesOnce`); an answer the hook's writer refuses with an exception releases the rules it claimed - .NET's console already swallows a broken pipe, and a hook killed on timeout runs no code, so neither of those releases (`RunAsync_WhenTheAnswerCannotBeWritten_ReleasesItsRulesSoTheNextCallCarriesThem`); a subagent is keyed on `session_id` plus `agent_id`, so it receives rules the main thread already saw (`PostToolUse_ForASubagentOfASessionThatSawTheRules_InjectsThemIntoTheSubagent`).
- **`get_diagnostics`, `analyze` and every edit's `errors=` counter apply the project's `DiagnosticSuppressor` analyzers to compiler diagnostics, as csc does (I764).** A warning-as-error such as `CS4014` that a suppressor silences no longer shows as an error the build never reports (`GetDiagnostics_OnAWarningAsErrorTheProjectsSuppressorSilences_ReportsNoErrorJustAsTheBuildDoes`, `EditDryRun_OnAProjectWhoseSuppressorSilencesAWarningAsError_CountsNoErrorInScope`).
- **`run_tests status="cancel"` stops a build or test run whose caller stopped waiting, and `RunInFlight` names it (I763).** A client that stopped waiting - a harness TaskStop of a backgrounded call, or a cancelled client token - left the run holding the solution until it drained (`RunTests_WhoseClientAbandonedTheCall_IsStoppedByStatusCancelAndFreesTheSolution`; why a client cancel does not reach the run is I775). Every `build`, `run_tests`, `rerun_failed`, `list_tests` and `clean` run now registers a stop handle; `run_tests status="cancel"` cancels it, kills the process tree and answers `CANCELLED <tool> after <n>s - the solution is free`, or `nothing to cancel` (`RunTests_StatusCancel_KillsTheRunWhoseCallerStoppedWaitingAndFreesTheSolution`). Format change: `status=` gains the reserved value `cancel`; detached ids stay `t<n>`.
- **Two tests no longer assume timing their subject cannot guarantee.** `PreToolUse_ForParallelWritesBelowUnseenRules_DeniesWithTheRulesAndNeverWithoutThem` asserts every answer of a parallel batch is a denial carrying the rules and that the rules are not shown twice - a sibling hook that starts after another claimed them is allowed, which the old "denies every one" assertion only passed by overlap (product race logged as I776). `ChangedFiles_OverTheSlowThreshold_NamesEveryGitPhase_AndItsUnchangedReplayCarriesNoStaleTiming` waits up to 15 s, not 3 s, for its `UNCHANGED` replay on a busy runner.

## [0.77.0] - 2026-10-15

> **Response-format change (MAJOR under this project's rules; on 0.x the MINOR segment carries it).**
> `delete_symbol` that empties a file now deletes it and adds a `deleted`, `would delete` or `kept` line;
> `edit_text` adds `NOTE oldText started inside the indentation of line N ...`; `run_tests filter=` carrying an
> HTML entity and `status=` with a non-terse id answer new errors; the `baseRef=` pre-existing note of `analyze`
> and `get_diagnostics` gains a steer; `write_text files=` without content names the `ref=HEAD` restore; and
> `replace_symbol` and `replace_symbol_body` take an optional `path=`.

### Added

- **Nested `CLAUDE.md` files now reach an agent that works through terse (I761).** Claude Code loads a
  folder's `CLAUDE.md` only when its own `Read`, `Edit` or `Write` touches a file below it, and the guard
  routes exactly those calls to terse - so a `UnitTests/CLAUDE.md` was never seen. `terse install --guard`
  now also registers `terse guard --folder-rules` on `PostToolUse` (every terse-sharp call), on
  `PreToolUse` (the writers that take `dryRun` and a path - `write_text`, `edit_text`, `add_member path=`
  and the `.resx`, XAML and Razor writers; symbol-addressed edits are covered only after the fact) and on
  `SessionStart` (`compact`). After a call, every `CLAUDE.md` between the session's directory - or, for a
  file outside it, the file's repository root - and a path the call's arguments or response named is
  injected as `additionalContext`, outermost first, once per session. Relative paths resolve against the
  named workspace (a sibling worktree or `.claude/worktrees/<name>`), the session directory, then any
  solution one folder below it; a path seen only in a response must fall under one of those. The session's
  own and ancestor `CLAUDE.md` files are skipped, because Claude Code already loaded them. The first
  path-addressed write below one the session has not seen is denied with its text, and the same call goes
  through on retry. Rules past the 8 000-character budget are named with the `read_text ... verbose=true`
  call that reads them. Each rule is claimed atomically in `~/.terse/folder-rules/<session>/`, so parallel
  calls inject it once - a call that loses the claim on a rule stops there, so no answer carries half of a
  rule set, and a `PreToolUse` that loses one denies all the same, so every parallel write below unseen rules is
  refused until the rules were shown; a compaction forgets the session, a new session prunes ones idle 7 days, and a
  ledger that cannot be written fails open - rules still injected, no write denied. Any failure exits 0
  with no output. An installed guard is brought up to date by the next `terse serve`. Covered by
  `PostToolUse_ForATerseReadBelowNestedRules_InjectsEachFolderOnceOutermostFirst`,
  `GuardFolderRules_DeniesTheFirstTerseWriteBelowRulesTheSessionHasNotSeen`,
  `Install_WithTheGuard_RegistersTheFolderRulesHookForTerseCallsWritesAndCompaction`,
  `Claim_AfterAParallelCallWonTheOutermostRule_ClaimsNothingSoNoAnswerCarriesHalfTheRules` and
  `PreToolUse_ForParallelWritesBelowUnseenRules_DeniesEveryOneOfThem`.
- **`replace_symbol` and `replace_symbol_body` take `path=` (user report 2026-10-15).** It resolves a short name
  inside that file first, exactly as `get_symbol_source path=` does, so `symbol="Submit" path="src/OrderService.cs"`
  no longer answers `unrecognized path`. It is refused beside `symbolIds=` rather than ignored, and - like
  `add_member path=` - a call carrying it is now checked by the folder-rules `PreToolUse` hook before it writes.
  Covered by `ReplaceSymbol_WithAPathHint_ResolvesAnAmbiguousNameInsideThatFile`,
  `ReplaceSymbol_WithAPathHintBesideSymbolIds_IsRefusedRatherThanIgnored` and
  `Writers_AreTheEditToolsThatNameAPath_AndNoPathlessSymbolReadBuildOrFormatTool`.

### Changed

- **`delete_symbol` deletes a file it leaves declaring nothing (user report 2026-10-15).** Deleting the only
  types of a file used to leave its `using` block and namespace behind. The answer now adds
  `deleted  <path> - it declared nothing but what this call deleted, so the file went too` (`would delete` on a
  `dryRun`), on both the single-id and `symbolIds=` paths, after the emptied text has gone through the compile
  gate. A file that still carries a `global using`, `#if`-disabled code, an assembly attribute or an `extern` is
  kept; one linked from outside its project's folder, compiled by a second project, or named explicitly instead of
  by glob answers `kept  <path> - ...` because deleting it could break a build, and a delete the file system refuses keeps the emptied file and says why. A real delete clears
  the undo history, because undo cannot restore a deleted file. Covered by
  `DeleteSymbol_OfAFilesOnlyTypes_DeletesTheFileAndSaysSo`, `DeleteSymbol_OfOneOfAFilesTwoTypes_KeepsTheFile`,
  `DeleteSymbol_OfAFilesOnlyVisibleType_KeepsAFileThatStillCarriesDisabledCodeOrAGlobalUsing` and
  `DeleteSymbol_OfAFilesOnlyTypeAsADryRun_SaysItWouldDeleteTheFileAndLeavesIt`.
- **`run_tests filter=` carrying an HTML entity is refused (user report 2026-10-15).** `&amp;` reached
  `dotnet test` as text, so an `&` clause never acted as AND and the run selected the wrong tests. The refusal
  names the decoded expression to send instead. Covered by
  `Selection_WithAFilterCarryingAnHtmlEntity_RefusesNamingTheDecodedExpression`.
- **`run_tests status=` with an id terse never issues says whose it is (user report 2026-10-15).** A client
  task id such as `k13gn1gew` used to be blamed on a restarted server; it now answers that terse ids look like
  `t1` and that a call the client backgrounded reports through the client. Covered by
  `Status_ForAnIdNotShapedLikeATerseRunId_SaysItBelongsToTheClientInsteadOfBlamingARestart`.
- **`write_text files=[{path}]` with no content names the single-file restore (user report 2026-10-15).** The
  remedy now says `files=` takes no `ref=` or `delete=` and gives the `write_text path="..." ref=HEAD` call.
  Covered by `WriteText_WithAFilesEntryCarryingOnlyAPath_NamesTheSingleFileRestoreItCannotTake`.
- **The `baseRef=` pre-existing note names how to list what it folded.** `analyze` ends it with
  `baseRef="" lists every finding in these files at once`, `get_diagnostics` with `drop baseRef= to list them`.

### Fixed

- **`edit_text` no longer lands an anchor that starts inside a line's indentation at the wrong depth (user
  report 2026-10-15).** `oldText="    Foo();\n"` on a line indented 8 matched its last 4 spaces, so a second
  `newText` line landed at column 4. The match now widens to the whole line and every `newText` line shallower
  than the file is re-indented, with `NOTE oldText started inside the indentation of line N (the file indents it
  8 column(s), oldText 4)`. Covered by `EditText_ForAnAnchorStartingInsideTheIndentation_ReindentsEveryInsertedLineToTheFileDepth`,
  `EditText_ForAnAnchorStartingInsideTheIndentation_ReindentsTheInsertedLineToTheFileDepth` and
  `Find_ForAnAnchorStartingInsideTheLinesIndentation_WidensToTheLineAndCarriesTheMissingIndent`.
- **`add_member` and `replace_symbol` indent a declaration's continuation lines once (user report 2026-10-15).**
  A multi-line field initializer or parameter list landed 4-8 columns too deep: the payload was shifted to the
  member column and the formatter then shifted it again by the first line's move. The first line now carries
  the member column, and a payload whose braces - or, without braces, whose continuation - already sit at the
  file's depth is not shifted at all, so both column-0 and file-depth payloads land as sent. Covered by
  `AddMember_WithAMultiLineDeclaration_IndentsItsContinuationLinesOnce`,
  `ReplaceSymbol_WithAMultiLineConstructorInEitherFrame_LandsTheParametersOneLevelDeep`,
  `Reindented_ForAContinuationSentAtTheFilesOwnDepth_LeavesItThereAndIndentsTheFirstLine` and
  `Reindented_ForAConstructorWhoseBracesSitAtTheMemberColumn_ShiftsNothingButTheFirstLine`.
- **The guard no longer denies shell text commands on files outside the solution (user reports 2026-10-15).**
  Three causes: words were split on spaces inside quotes, so a fragment of an `awk`/`sed`/`grep` program
  became a relative "path" judged inside the tree - and the replacement call named it (`read_text path="#/{print"`);
  a literal `cd` stopped being followed as soon as the command held a `|` anywhere, `||` included; and a `for`
  loop's words were joined into one path (`/tmp/r_5.10.13 5.10.12.json`). Words now split outside quotes only, a
  `cd` is followed into every later statement whatever pipes they hold (a `cd` inside a pipeline or an `||` chain
  still moves nothing), and a joined loop that is denied is re-judged one word at a time, up to 16, when the
  command binds a single loop variable - nested loops keep the joined verdict, because judging the words pairwise
  would skip the combinations the shell really runs. Covered by
  `Guard_ForAPipelineAfterALiteralCdOutOfTheTree_JudgesItInThatDirectory`,
  `Guard_ForACdOrALoopWordTheShellMayNotTake_KeepsJudgingInTheTree`,
  `Guard_ForAQuotedProgramWithSpacesOrALoopWordInsideAnOutOfTreePath_AllowsIt`,
  `Guard_ForAQuotedProgramWithSpacesInTheTree_NamesTheFileItReadsNotAFragmentOfTheProgram` and
  `Guard_ForALoopWhoseWordsLandInsideTheTree_StillDenies`.
- **`analyze`, `get_diagnostics` and `gate` with `baseRef=` no longer treat a pure deletion as touching the line
  above it (user report 2026-10-15).** Deleting one dead member put its neighbour inside a "changed" range, so
  pre-existing dead code surfaced one item per edit. A deletion hunk now covers no surviving line. Covered by
  `Covers_ForAPureDeletion_TouchesNoSurvivingLine`.

## [0.76.0] - 2026-10-10

> **Response-format change (MAJOR under this project's rules; on 0.x the MINOR segment carries it).**
> `read_text`, `get_file_outline` and `get_symbol_source` with `ref=` on a file added after that ref answer
> `ABSENT  <path> at <ref> - ...` instead of `ERROR InvalidArgument: git exited 128`; a `root=` that does not
> exist, `WorkspaceNotFound` and an out-of-root `project=` keep their error codes with new messages and
> remedies; a slow `changed_files` gains a `timing` line; a gated edit of a tool schema gains a `schema` trailer.

### Changed

- **`delete_symbol` names the usages that block it (I730).** A refusal used to say only `'observed' still has
  1 usages`, though the description says it lists them, and one reporter blamed the wrong batch member. The
  first line is unchanged; under it come one `path:line:col  Type.Member` line per outside usage,
  workspace-relative and in file order, at most 5, then `+N more - find_usages lists them all`, on both the
  single-id and `symbolIds=` paths. Covered by `DeleteSymbol_StillReferenced_NamesEachUsageByFileLineAndDeclaration`
  and `DeleteSymbol_WithSymbolIdsWhereOneIsReferencedOnlyInsideAnother_DeletesBothAsOneEdit`.
- **`find_files` answers `root=` or `depth=` alone instead of asking for a glob (I742).** `find_files root="C:/logs"`
  lists every file there and `find_files depth=1` answers the shape of the whole workspace. A call with none of
  `glob`, `name`, `globs`, `root` or `depth` is still refused, and its remedy now names `depth=1`. Covered by
  `FindFiles_WithOnlyRootOrOnlyDepth_ListsEveryFileInsteadOfAskingForAGlob` and
  `FindFiles_WithNoGlobNameRootOrDepth_IsRefusedNamingTheShapeListing`.
- **`edit_text` splits a re-indented anchor once per search instead of once per file line (I737).** Matches are
  unchanged. Covered by `Find_ForTheSecondOccurrenceOfADedentedAnchor_AnswersTheSecondRegion`,
  `Find_ForAnAnchorEndingWithANewline_ConsumesTheFilesLineBreak`,
  `Find_ForADedentedAnchorStartingMidLine_StartsAtTheColumnAndFlagsMidLine`,
  `Find_ForADedentedAnchorEndingMidLine_MatchesThroughTheLinePrefixAtOneOffset` and
  `Find_ForADedentedAnchorThatOccursTwice_ReportsBothOccurrences`.
- **The `analyze` prefix filter and the reworded `edit_text` no-match answer are pinned by tests (I738).** Covered by
  `Analyze_WithAPrefixId_KeepsTheFindingsItNamesAndDropsEveryOther`,
  `EditText_WhenTheSnippetIsAbsent_RefusesAndSaysHowManyItMatched` and
  `EditText_ForAnAnchorWhoseLinesDriftToDifferentDepths_SaysNoOneReindentationFits`.
- **`edit_text force=true` on a compiled `.cs` file runs through the compile gate (I740).** It was the second most
  common C# edit path - 2 654 of 6 759 C#-source edits (39%) over 30 days - and ungated: builds preceded only by such
  edits came back red with a `CS` error 8.7% of the time (17/196), against 2.3% (3/130) after gated edits. The text
  edit is applied exactly as before - any snippet, an attribute, a using block - and then staged through `EditGate`:
  a new compile error rolls it back with `ERROR CompileRegression`, a `dryRun` prints `errors=N (+D) warnings=N (+D)`,
  and an `edits=` batch touching several `.cs` files is gated as ONE change, so a rename and its caller land
  together; a regression in a batch writes none of its files, markdown entries included. Response-format change: a
  gated success names the workspace-relative path where it named the bare file. A `.cs` file no project compiles,
  and one outside the workspace, stay a plain text write; the new optional `allowErrors=true` restores the raw
  write. Covered by `EditText_WithForceOnACompiledFile_RollsBackAnEditThatIntroducesACompileError` and
  `EditText_WithABatchAcrossTwoCompiledFiles_GatesItAsOneChange`. Only a file that is already a document is gated,
  so one its project excludes (`<Compile Remove>`) stays a raw write
  (`EditText_WithForceOnAFileItsProjectExcludesFromCompile_WritesItRawInsteadOfGatingIt`). In a gated batch, a file
  whose own anchors partly missed answers `<file>  edits=a/t` with its `FAILED edit N` lines under it
  (`EditText_WithAGatedBatchWhereAnAnchorMisses_NamesTheFileAndItsTallyAboveEachFailure`).
- **`read_text` takes Read's own `offset` and `limit`, and `build` takes `timeoutSeconds` (I753).** `offset` binds to `startLine` and `limit` to `maxLines`, with Read's meaning: a 1-based start line and a line count from it. Neither is advertised, so the schema costs nothing more. `build timeoutSeconds` is 1-3600 with a default of 600, the same 10 minutes it was hard-coded to, and a build that reaches it now answers `WARNING the build timed out after <n> ms; remedy: raise timeoutSeconds - it was <s>, the maximum is 3600`. Covered by `Apply_BindsReadsOffsetAndLimit_ToReadTextsStartLineAndMaxLines`, `ReadsOffsetAndLimit_BindToReadTextsStartLineAndMaxLines_InsteadOfAnsweringInvalidArgument`, `BuildDeadline_ForATimedOutBuild_NamesTheBudgetItRanUnderAndTheMaximum` and `Build_WithTimeoutSeconds_StopsAtThatBudgetAndSaysSo`.
- **A gated C# edit that changes an `[McpServerTool]` schema prices it on its success line (I744).** When `edit_text force=true`, `write_text` or a symbol edit changes a tool's name, `[Description]` or parameter text, the file's line ends with `  schema <tool>=<N> tokens (cap 1024, left=<M>)` or `over=<M>`, estimated HEURISTIC from the working tree on the running server's frame the way `workspace_status tools=true` does it. Only tools whose schema text changed are priced, a file with no `McpServerTool` pays nothing, and the raw `allowErrors=true` path - `edit_text` and every symbol edit - is unchanged and pays nothing. Covered by `ReplaceSymbol_WithAllowErrorsOnAToolDescription_StaysTheCheapDiffWithNoSchemaEstimate`, `Trailer_ForAToolWhoseDescriptionChanged_PricesItOnTheInstalledFrameAgainstTheCap_AndSkipsTheUnchangedOne`, `Trailer_WhenNoToolChanged_IsEmpty`, `TrailerAsync_ForAnEditedDescriptionOfAnUninstalledTool_PricesItOnTheFrameHeuristicUnderTheCap`, `Observe_PublishesTheInstalledFrameThatTheEditTrailerPricesAgainst` and `EditText_ForcedOnAToolDescription_EndsItsSuccessLineWithThatToolsSchemaEstimateAndTheCap`.
- **A missing `root=` directory names its nearest existing ancestor (I746).** `find_files`, `search_text`, `search_regex` and the git tools with a `root=` that does not exist answered `'<dir>' is not a document in the loaded workspace`; they now answer `ERROR DocumentNotFound: directory '<dir>' does not exist - the nearest existing ancestor is '<parent>'` with the `find_files root=` listing of that parent as the remedy. The error code is unchanged. A `root=` naming an existing file answers `'<path>' is a file, not a directory` instead. Covered by `Refused_ADirectoryTwoLevelsBelowAnExistingOne_NamesThatOneAndListsIt`, `Refused_AnExistingFile_SaysItIsAFileRatherThanAMissingDirectory` and `FindFiles_WithARootThatDoesNotExist_NamesItsNearestExistingAncestor`.
- **`ref=` on a file added after that ref answers ABSENT (I752).** `read_text`, `get_file_outline` and `get_symbol_source` with `ref=` answered `ERROR InvalidArgument: git exited 128: fatal: path '...' exists on disk, but not in '<ref>'` with a remedy blaming the ref; they now answer `ABSENT  <path> at <ref> - the working tree holds it and that revision does not, so it was added after <ref>`, and `write_text ref=` refuses with `<path> is ABSENT at <ref>` naming `write_text delete=true` as the restore. A missing ref still answers `ERROR InvalidArgument`. Covered by `RefRead_AFileAddedAfterTheRef_IsRecognisedAsAbsent`, `RefRead_ABadRevision_IsNotMistakenForAnAbsentFile`, `ReadText_AtARefThatPredatesTheFile_AnswersAbsentRatherThanBlamingTheRef`, `GetFileOutline_AtARefThatPredatesTheFile_AnswersAbsent`, `GetSymbolSource_AtARefThatPredatesTheFile_AnswersAbsent` and `WriteText_RestoringFromARefThatPredatesTheFile_NamesDeleteAsTheRestoreAndWritesNothing`.
- **`WorkspaceNotFound` names the solution beside the root that was never loaded (I750).** When the hint names an existing directory, as a sibling of a loaded root or as an absolute path, the remedy opens with `it is not loaded - load_workspace path=<its solution> loads it; find_files, search_text, search_regex and changed_files answer it without a load with root=<dir>`; several solutions are all listed, and with none it falls back to its projects. Nothing is loaded automatically. Covered by `Unloaded_ForASiblingOfALoadedRootHoldingOneSolution_NamesThatSolutionAndNotItsProject`, `Resolve_WithAHintNamingAnUnloadedDirectoryHoldingASolution_NamesLoadWorkspaceForIt` and `GetSymbolSource_WithAWorkspaceHintNamingAnUnloadedDirectory_NamesLoadWorkspaceForItsSolution`.
- **`build`, `run_tests`, `list_tests` and `clean` name the load for a project outside the root (I751).** `project=` naming an existing `.csproj`/`.vbproj`/`.fsproj` outside the loaded root still answers `OutOfWorkspace`, but the remedy reads `load_workspace path=<it> loads it; then pass workspace=<its name> to build, run_tests, list_tests or clean`. A missing or non-project path keeps the old remedy. Covered by `ResolveProject_ForAnExistingProjectFileOutsideTheRoot_NamesLoadWorkspaceAndTheWorkspaceToPassNext`, `ResolveProject_ForAMissingProjectFileOutsideTheRoot_KeepsThePlainRemedy` and `Build_ForAnExistingProjectFileOutsideTheWorkspace_NamesLoadWorkspaceAndTheWorkspaceToPassNext`.
- **A slow `changed_files` says which phase spent the time (I754).** A listing over 10 s ends with one `timing stamp=<ms> numstat=<ms> name-status=<ms> ls-files=<ms>` line: the watcher sync and git-state stamp, `git diff --numstat`, `git diff --name-status` and `git ls-files --others`. A fast listing, a failure and an `UNCHANGED` replay never carry it. `TERSE_LISTING_TIMING_MS` overrides the threshold. Covered by `Appended_OverTheThreshold_AddsOneLineNamingEveryPhaseInWholeMilliseconds` and `ChangedFiles_OverTheSlowThreshold_NamesEveryGitPhase_AndItsUnchangedReplayCarriesNoStaleTiming`.

### Fixed

- **Every remaining alias pair refuses two different values instead of silently keeping the first (I731).**
  `symbolId`/`symbol` on `get_symbol`, `get_symbol_source`, `get_type_outline`, `find_usages`,
  `find_implementations`, `replace_symbol_body`, `replace_symbol`, `delete_symbol`, `rename_symbol` and
  `change_signature`; `typeSymbolId`/`symbol` on `extract_interface`, `move_type_to_file` and
  `move_type_to_namespace`; `typeSymbolId`/`symbol`/`symbolId` on `add_member`; `minSeverity`/`severity` on
  `analyze` and `get_diagnostics`; and `path`/`workspace` on `unload_workspace` answer `ERROR InvalidArgument`
  naming both spellings and values, as the file tools have since 0.75.0. The same value twice is still accepted.
  Covered by `AliasedParameter_PassedTwiceWithDifferentValues_IsRefusedNamingBothInsteadOfDroppingOne`,
  `GetSymbolSource_WithSymbolIdAndTheSameSymbol_AnswersThatMember`,
  `Clash_WithTwoDifferentValues_NamesBothSpellingsAndOffersEachAlone`,
  `Clash_WithOneValueOrTheSameValueTwice_AnswersNull` and
  `Clash_WithAThirdSpellingDifferingFromTheFirst_IsRefusedNamingThatPair`.
- **`search_symbols` reads `kind=` the same way on both of its paths (I732).** A kind in any case (`kind=Class`)
  now reaches the referenced-assembly fallback instead of being declined there after the source search accepted
  it, and the fallback applies the kind, so `kind=interface` no longer lists a referenced class and its count is
  taken after the filter. Covered by
  `SearchSymbols_WithACapitalisedTypeKindAndNoSourceMatch_AnswersFromTheReferencedAssemblies`,
  `SearchSymbols_WithKindInterfaceAndOnlyAReferencedClassMatching_ListsNoClass` and
  `SearchSymbols_WithKindInterfaceInAnyCase_StillListsAReferencedInterface`.
- **The guard no longer takes a `sed`/`grep` script or a `2>/dev/null` for a path in the tree (I741).** A scratch
  command such as `sed -i "s/a/b/" <temp>/extract.py` or `ls <temp> 2>/dev/null` was denied as "judged inside the
  .NET tree" and routed to `edit_text path="s/..."` or `find_files glob="2>/dev/null"`. A pattern command's first
  positional token is now its script unless `-e`/`-f`/`--regexp`/`--expression`/`--file` already gave it, a redirect to a sink or a file descriptor is never an operand, and a redirect
  to a file is judged by its target. `sed -i` of a `.cs` file, `ls src 2>/dev/null`, `cat README.md`, a write
  redirect into the tree and a `$(...)` substitution stay denied, and `ls 2> /dev/null` in a .NET tree, which was
  allowed, is now denied like `ls`. Covered by
  `Inspect_ForAScriptOrRedirectThatLooksLikeAPathBesideAnOperandOutsideTheTree_AllowsIt`,
  `Inspect_ForAnInTreeOperandBesideASinkRedirectOrAnEditScript_StillDeniesItAndNeverRoutesToTheRedirect`,
  `Inspect_ForAnInPlaceSedOfAnInTreeFile_RoutesToTheFileNotTheScript` and
  `Inspect_ForABatchListingASubstitutedDirectory_StripsItAndNeverRoutesToItsRedirect`.
- **Archive reads resolve the way a path does (I736).** `read_text` takes a workspace-relative archive
  (`artifacts/nupkg/x.nupkg!/a.xml`), resolved against the workspace root; a `!` inside a directory name no longer
  splits the path, because each `!/` is tried until its prefix is an existing file. Response-format change: a
  `.zip`/`.nupkg` held open with no read sharing answers `ERROR FileLocked` from `read_text` and `find_files root=`
  instead of `ERROR Internal`, and `depth=` beside an archive `root=` is refused instead of silently ignored.
  Covered by `Entry_ResolvesARelativeArchiveAgainstTheRootAndSkipsABangInADirectoryName`,
  `ListAsync_OnAnArchiveHeldWithNoReadSharing_AnswersFileLocked`,
  `ReadText_WithAWorkspaceRelativeArchiveUnderADirectoryWithABang_ReadsThatEntrysText`,
  `ReadText_OnAnArchiveHeldWithNoReadSharing_AnswersFileLockedForTheReadAndTheListing` and
  `FindFiles_WithAnArchiveRootAndDepth_RefusesTheFoldInsteadOfIgnoringIt`.
- **`add_member typeSymbolIds=` naming one type twice joins its declarations into one insertion (I734).** It
  answered `two of the batched edits overlap - one declaration contains the other`, a message about nesting, and the
  retry re-sent every declaration grouped by type. Entries resolving to the same type - under any spelling - now
  land as one insertion in the order sent; an enum's values join with a comma. Covered by
  `AddMember_WithTypeSymbolIdsNamingOneTypeTwice_JoinsItsDeclarationsIntoOneInsertion` and
  `AddMember_WithTypeSymbolIdsNamingOneEnumInTwoSpellings_JoinsItsValuesIntoOneInsertion`.
- **`usings=` skips a namespace a global using already imports (I735).** `add_member`, `replace_symbol` and
  `replace_symbol_body` added `using System.Globalization;` to every file of a batch whose project declares
  `global using System.Globalization;`, leaving one `CS8019` per file. A requested namespace that a `global using` of
  the document's own compilation imports - a `GlobalUsings.cs` or the SDK's implicit-usings file - is now dropped
  before the directive is written. Covered by
  `AddMember_WithTypeSymbolIdsAndAUsingTheImplicitGlobalUsingsImport_LandsNoDirective` and
  `AddMember_WithAGloballyImportedUsingBesideOneTheFileNeeds_LandsOnlyTheNeededOne`.
- **`add_member before=`/`after=` and `replace_symbol` addBefore/addAfter place a documentation-id anchor on its
  overload (I733).** A doc id spelled with keyword-alias types (`Pick(System.String)`) or braced generics
  (`Weigh(Fixture.Trading.Boxed{Fixture.Trading.IHandler})`) never matched the source spelling, so overloads that sit
  apart were refused as ambiguous and adjacent ones landed beside the first overload. The id is now also respelled
  the way source declares it and tried after the raw spelling at every tier but the name-only one. Covered by
  `AddMember_AnchoredOnADocumentationIdWithKeywordAliasesOrBraces_LandsBesideThatOverload`,
  `FromDocumentationId_RespellsTheParameterListTheWaySourceDeclaresIt` and
  `FromDocumentationId_OfABracedGenericParameter_IsStructurallyTheOutlineSpelling`.
- **A `replace_symbol` retryWith token holds `rename=` and the `addBefore=`/`addAfter=`/`addPosition=` placement (I743).** A renaming batch rejected by the gate replayed without its rename and was refused `declares 'X', but the paired symbolId addresses 'Y'`, and a held `add=` helper replayed at the end of the type. Both are now held beside `add=`/`usings=`; a passed placement still outranks the held one. Covered by `ARenamingBatchRetriedWithFix_KeepsTheRenameTheTokenHolds` and `AHeldPlacement_LandsTheAddedHelperWhereTheRejectedCallAskedFor`.
- **`add_member`, `replace_symbol add=` and a joined `typeSymbolIds=` insertion separate the new members by exactly one blank line (I745).** A blank line between two declarations in the sent text landed as two, so the insertion changed one line more than it asked and cost a `format` call. Covered by `AddMember_WithABlankLineBetweenItsDeclarations_SeparatesThemByExactlyOneBlankLine` and `AddMember_WithTypeSymbolIdsJoiningTwoEntries_SeparatesThemByExactlyOneBlankLine`.
- **A parse failure in an `add_member typeSymbolIds=` entry joined with another for the same type names its own index (I747).** The joined text was parsed as one, so the error named the first entry with an offset into the merged text; each joined entry is now parsed on its own first. Covered by `AddMember_WithTypeSymbolIdsJoiningAnUnparsableEntry_NamesThatEntrysOwnIndex`.
- **The guard no longer denies a relative read after a `cd` it cannot resolve (I749).** `cd "$(cygpath -u "$S")"; cat f.md` and `cd "$UNSET"; cat f.md` were denied with `read_text path="f.md"`, which resolves against the workspace root and names another file or none. A `cd`/`pushd` whose target still holds a `$` or backtick once the command's own assignments are filled in now leaves the shell-text rows in an unknown directory, where a relative operand cannot be proven in-tree and is allowed; a rooted in-tree operand and every .NET source operand are still denied, and the git, dotnet and write rows keep judging the working directory. Covered by `Guard_ForATextReadAfterACdItCannotResolve_AllowsTheRelativeOperandItCannotProveInTree` and `Guard_ForATextReadAfterACdThatResolvesInTheTreeOrThatNamesSource_StillDeniesIt`.
- **`ToolContextTests.RootOnlyTools_WhileThePreloadIsRunning_AnswerWithoutWaitingAndAsTheLoadedWorkspaceWould` no longer races the E2E assembly (I748).** The solution-wide `dotnet test` runs the unit and E2E assemblies in parallel, and an E2E edit to the shared fixture landed inside the test's window; it now compares against a private committed git copy of the fixture (`TemporarySolution.CreateRepositoryAsync`) and also asserts no answer is an `ERROR` and `changed_files` names the deliberate edit.

## [0.75.1] - 2026-10-07

### Fixed

- **The 0.75.0 release workflow went red on a timing-dependent test, so 0.75.0 was never published; 0.75.1
  carries the same changes.** `GitRunner_ACancelledRead_AnswersCancelledRatherThanAnArgumentError` drove a
  real `git --version` with a pre-cancelled token, and on the release runner git exited before the
  cancellation was observed, so the read succeeded. It now asserts the `Stopped` to `Cancelled` mapping on
  `GitRunner.Answer` directly, like its three siblings. No tool behaviour changed.

## [0.75.0] - 2026-10-07

> **Response-format change (MAJOR under this project's rules; on 0.x the MINOR segment carries it).** A
> cancelled git read answers `ERROR Cancelled` and an undrained one the new `ERROR Incomplete` instead of
> `InvalidArgument`; `search_text`, `search_regex` and `find_files` refuse an alias passed beside its
> parameter with a different value; `search_symbols` refuses an unknown `kind=`. New: `find_files root=` and
> `read_text` reach inside a `.zip`/`.nupkg`, `ids=` takes a `PREFIX*`, `load_workspace` takes a directory,
> and `add_member typeSymbolIds=` takes an enum.

### Added

- **`find_files root=` lists the entries of a `.zip` or `.nupkg` file, and `read_text path=<archive>!/<entry>`
  reads one (I703).** Inspecting the packed packages for I686 cost 3 `python zipfile` Bash calls, and log zips
  cost the same in other repositories - about 10 of 264 sessions. An absolute archive file passed as `root=`
  answers `N entries`, one entry path per line, directory entries skipped, with `glob=` and `name=` filtering
  entry paths and `stamps=true` adding each entry's UTC last-write time and uncompressed bytes. `read_text`
  reads one text entry through the same presentation as a file - `maxChars=`, `tail=`, line ranges,
  `headings=` - refuses a binary entry the way it refuses a binary file, and refuses an entry over 16 MB
  uncompressed rather than inflating it. A file that is not a zip answers `is a file but not a zip archive`,
  and a missing entry names the `find_files root=` call that lists them. No parameter was added. Covered by
  `FindFiles_WithAnArchiveRoot_ListsItsFileEntriesWithTheirSizes`,
  `FindFiles_WithAnArchiveRootAndAGlob_KeepsOnlyTheMatchingEntries`,
  `ReadText_WithAnArchiveEntryPath_ReadsThatEntrysText`, `ReadText_WithABinaryArchiveEntry_RefusesItAsBinary`,
  `ReadText_WithAMissingArchiveEntry_NamesTheListingCall`, `FindFiles_WithARootFileThatIsNotAnArchive_SaysSo`
  and `Entry_SplitsAnExistingAbsoluteArchiveAtItsBang`.

- **`analyze ids=` and `cleanup ids=` accept a trailing-wildcard prefix (I726).** `ids=CS*,CA*,IDE*,xUnit*`
  answered `NOT_ENABLED` for every entry, because each was compared as a whole id, so a family filter cost
  one re-run per family. An entry ending in `*` now keeps every diagnostic whose id starts with the rest,
  case-insensitively, and is `NOT_ENABLED` only when no declared, emitted, compiler or dead-code id can
  start with it; an id without `*` matches exactly as before, and the JSON-array spelling reads the same.
  Covered by `Matches_TreatsATrailingStarAsAPrefixAndEverythingElseAsAnExactId`,
  `Unsupported_WithAPrefixNoDeclaredIdStartsWith_NamesOnlyThatPrefix`,
  `Wants_WithAPrefixId_KeepsEveryDiagnosticOfThatFamilyAndNoOther`,
  `Producing_WithAPrefixId_SelectsTheAnalyzersOfThatFamily`,
  `Analyze_WithATrailingWildcardId_FiltersByPrefixInsteadOfDeclaringItNotEnabled` and
  `Analyze_WithAWildcardNoDeclaredIdStartsWith_SaysNotEnabled`.

### Changed

- **`add_member typeSymbolIds=` accepts an enum beside a class (I706).** A batch naming an enum answered
  `declarations[0]: the target is not a type declaration`, so a new enum value and its first use - a new
  error code and the `Errors` factory that returns it - always cost two calls. An enum entry now takes enum
  member names, exactly as a single `typeSymbolId=` enum does, and the whole batch lands as ONE
  compile-gated edit; a declaration that is not an enum value is refused at its own index. Covered by
  `AddMember_WithTypeSymbolIdsPairingAnEnumWithAClass_LandsTheEnumValueAndItsFirstUseAsOneEdit` and
  `AddMember_WithTypeSymbolIdsSendingAMethodToAnEnum_IsRefusedAsNotEnumMembersAtItsIndex`.
- **`load_workspace path=<directory>` loads the one solution directly in it (I709).** A directory answered
  `ERROR InvalidArgument: FileNotFoundException` with a remedy pointing at `search_symbols`/`find_files`,
  so every directory load cost a retry. A directory holding exactly one `.slnx`/`.sln`/`.slnf` - or, with
  none, one `.csproj` - now loads it, and a whole solution beside its own `.slnf` counts as one. Several
  candidates answer `InvalidArgument` naming each as a `path=` to pass; none directly in the directory
  answers a remedy naming `discover=true`. Covered by
  `LoadWorkspace_WithADirectoryHoldingASolutionAndItsFilter_LoadsTheSolution`,
  `LoadWorkspace_WithADirectoryHoldingTwoProjects_ListsThemAsPathsToPass`,
  `LoadWorkspace_WithADirectoryHoldingNoSolutionDirectly_PointsAtDiscover`,
  `SolutionIn_ASolutionBesideItsFilter_AnswersTheWholeSolution` and
  `SolutionIn_TwoSolutions_RefusesAndNamesBothAsPathsToPass`.

### Fixed

- **A cancelled or undrained git read stops answering `ERROR InvalidArgument` (I705).** Every git-backed
  tool (`changed_files`, `diff_symbols`, `diff_text`, `history`, `read_text ref=`, `analyze changed=`)
  told the agent its arguments were wrong when the request was cancelled or git's output stream stayed
  open after it exited. Response-format change: a cancelled read now answers `ERROR Cancelled` and an
  undrained one `ERROR Incomplete` - a new code - each with a remedy saying the arguments were fine. A
  git timeout still answers `Timeout`, and a non-zero git exit still answers `InvalidArgument`. Covered by
  `GitRunner_ACancelledRead_AnswersCancelledRatherThanAnArgumentError`,
  `GitRunner_AnUndrainedStream_AnswersIncompleteRatherThanAnArgumentError`,
  `GitRunner_ARunKilledAtTheDeadline_AnswersTimeoutBeforeCancelled` and
  `GitRunner_ANonZeroExit_KeepsTodaysArgumentAnswer`.
- **`history tags=true remote=true` joined origin's tags against a capped local list (I729).** The local half
  was read with the same `--count=maxResults+1` as a plain listing, so every pushed tag older than the cap was
  reported `local=no remote=yes`, and those rows, listed first in ls-remote's byte order, filled the cap with
  `v0.1.0`, `v0.1.1`, `v0.10.0`... while the tags a release check asks about were cut. Every local tag is now
  read before the join, and the rows only origin has are sorted newest version first, ahead of the local
  rows, which stay newest first. Covered by
  `MergedTags_ForSeveralTagsOnlyTheRemoteHas_ListsThemNewestVersionFirstAndJoinsPeeledLines` and
  `History_WithTagsAndRemoteUnderACap_JoinsEveryLocalTagAndListsNewestFirst`.
- **`search_symbols kind=type` matches every named type, `kind=record` matches records, and an unknown kind
  is refused (I728).** `kind=type` answered `0 symbols` and blamed the referenced-assembly fallback for a source
  `readonly record struct`, because no symbol's kind ever read `type`; `kind=record` matched no source
  declaration because a record's type kind is `class` or `struct`; `kind=bogus` answered a silent `0`.
  `kind=type` now matches every class, struct, record, interface, enum and delegate and still reaches the
  fallback; `kind=record` matches record classes and record structs; `kind=class` and `kind=struct` are
  unchanged. Response-format change: an unknown kind answers `ERROR InvalidArgument` naming the 14 accepted
  kinds, and the `kind` parameter lists them. Covered by
  `SearchSymbols_WithKindTypeOrRecord_MatchesRecordStructsAndRecordClasses`,
  `SearchSymbols_WithAnUnknownKind_IsRefusedNamingTheAcceptedKinds`,
  `IsKnown_AcceptsEveryAdvertisedKindAndNoKind`, `IsKnown_RefusesAKindNoSymbolCanCarry` and
  `Refusal_NamesTheKindAndEveryAcceptedKind`.
- **`terse call workspace_status tools=true` prices the worked-example tools as the MCP session does
  (I707).** The CLI path advertised the surface without the `example:` suffix the stdio `tools/list`
  appends to `find_files`, `search_text`, `search_regex`, `package_add` and `package_remove`, so a probe
  under-priced each by its suffix (`find_files 752` against `765`) and disagreed with the schema census.
  Both paths now decorate through one `ToolExamples.Decorate`. Covered by
  `Call_WorkspaceStatusWithTools_PricesEveryPromotedExampleToolExactlyAsTheStdioSessionDoes` and
  `Decorate_AppendsTheExampleToAPromotedToolOnceAndLeavesEveryOtherToolAlone`.
- **During the startup preload, `read_text` and the rest of `find_files` answer at once too (I702).** I689
  left `read_text` of a workspace-relative path (and its `paths=` batch), `find_files tracked=true` and
  `find_files globs=` with several globs waiting for the whole load. They now answer from the preload
  solution's directory - the tracked set from `git ls-files` at that root - byte-identical to the answer after
  the load. A path the preload root cannot answer still waits: a missing file (its "declared in" hint needs
  Roslyn), a path that resolves outside the root, a whole `.cs` read (it answers the outline) and `ref=`. An
  absolute path inside the preload root is no longer treated as outside the workspace during the preload, so a
  whole read of an absolute `.cs` path there answers the outline instead of raw text tagged
  `outside-workspace`. Covered by
  `ReadsAndListings_WhileThePreloadIsRunning_AnswerWithoutWaitingAndAsTheLoadedWorkspaceWould` and
  `ReadText_OfAnAbsoluteCsPathWhileThePreloadIsRunning_AnswersTheOutlineTheLoadedWorkspaceWould`.
- **`search_text`, `search_regex` and `find_files` refuse an alias passed beside its parameter with a
  different value instead of silently dropping one (I724).** `path=` is an alias for `glob=` (and on
  `find_files` so are `pattern=` and `query=`), and `pattern=` an alias for `query=`; `search_text
  path=fixtures/FixtureSolution glob=**/*.cs` kept the glob and searched the whole tree, answering 32 lines
  from 18 files of which 13 lay outside the directory asked for. Response-format change: the pair now answers
  `ERROR InvalidArgument` naming both parameters and both values; where the two are a directory and a pattern
  whose meaning survives the join, the remedy carries the ready glob (`glob="fixtures/FixtureSolution/**/*.cs"`),
  and for two queries it offers `queries=[...]`. The same value under both spellings, or one left blank, is
  still accepted. Covered by `SearchText_WithGlobAndADifferentPath_IsRefusedNamingBothInsteadOfDroppingThePath`,
  `SearchText_FollowingTheComposedGlobRemedy_CountsOnlyTheFilesUnderThatDirectory`,
  `SearchRegex_WithQueryAndADifferentPattern_IsRefusedOfferingQueriesInsteadOfDroppingOne`,
  `FindFiles_WithTwoSpellingsOfGlob_RefusesDifferentValuesAndAcceptsTheSameOne`,
  `ScopeRemedy_WithADirectoryAndAPattern_NamesTheGlobThatSearchesThePatternInsideIt`,
  `ScopeRemedy_WithARootAnchoredPattern_OffersNoComposedGlobBecauseItsMeaningWouldChange` and
  `Chosen_WithOneValueOrTheSameValueTwice_AnswersThatValue`.
- **`add_member before=`/`after=` resolve a qualified or namespace-qualified anchor to its overload (I708).**
  The spelling an outline prints, `AnalysisService.Keep(Diagnostic, ...)`, carried its type qualifier into
  every signature tier, so only the name tier matched: overloads that do not sit together were refused as
  ambiguous, and adjacent ones placed the member beside the first overload instead of the one named. The
  structural tier now drops the qualifier and compares each parameter by namespace suffix, the way symbol ids
  already resolve. Covered by
  `AddMember_AnchoredOnTheQualifiedSpellingAnOutlinePrints_PicksThatOverloadAmongScatteredOnes`,
  `AddMember_AnchoredOnANamespaceQualifiedParameterList_LandsBesideThatOverloadNotTheFirst` and
  `SameStructure_ComparesTheMemberAndEachParameterBySuffix`.
- **A batched documentation id resolved through the name path now says so (I710).** `get_symbol_source`,
  `get_symbol` and `get_type_outline` with `symbolIds=` resolved a keyword-spelled or parameter-less id by
  name silently, while the same id passed as `symbolId=` ended `resolved from name: <id>`. Each such entry
  now carries that line after its own block; an id that resolved exactly carries none. The edit batches
  (`replace_symbol`/`delete_symbol symbolIds=`, `add_member typeSymbolIds=`) are unchanged: their success
  answer is one line per file. Covered by
  `GetSymbolSource_WithSymbolIdsHoldingAKeywordSpelledId_TagsOnlyThatEntryResolvedFromName`,
  `GetSymbol_WithSymbolIdsHoldingAMethodIdWithoutItsParameterList_SaysWhichIdItTook` and
  `GetTypeOutline_WithSymbolIdsHoldingAShortNamespaceTypeId_TagsThatEntryResolvedFromName`.
- **`edit_text` matches a multi-line anchor pasted from a dedented payload when its first line starts
  mid-line or lost its indentation, or its last line ends mid-line (I725).** A batch of anchors copied from
  `get_symbol_source` failed 5 of 15 entries with `starts mid-line or sits shallower`, because the re-indent
  matcher accepted only whole lines whose pad the first line fixed. Every line must now fit one common
  indentation offset: interior lines match whole, the last may be a prefix of its file line, and a second pass
  lets the first be a suffix of its file line. `newText` is re-indented by that offset, and its first line is
  left unindented when the match starts mid-line, so it no longer lands four columns too deep. Lines at
  different depths, a file shallower than the anchor and an anchor that fits twice are still refused. Covered
  by `Find_ForADedentedAnchorEndingMidLine_MatchesThroughTheLinePrefixAtOneOffset`,
  `Find_ForADedentedAnchorStartingMidLine_StartsAtTheColumnAndFlagsMidLine`,
  `Find_ForAnAnchorWhoseFirstLineLostItsIndentation_ReindentsTheRestByTheirCommonOffset`,
  `Find_ForAMidLineAnchorWhoseLinesDriftToDifferentDepths_StaysUnmatched`,
  `Find_ForAMidLineAnchorThatFitsTwoPlaces_ReportsBothSoTheEditIsRefused`,
  `EditText_WithDedentedAnchorsThatStartOrEndMidLine_ReindentsNewTextByTheCommonOffset` and
  `EditText_ForAnEditsBatchOfDedentedAnchorsThatStartOrEndMidLine_AppliesEveryEntryReindented`.

## [0.74.0] - 2026-10-07

> **Behaviour and response-format change (MAJOR under this project's rules; on 0.x the MINOR segment
> carries it).** The `PreToolUse` guard denies an `&&` chain carrying a replaced command whole instead of
> stripping that link; the repeat footer of `build`/`run_tests`/`rerun_failed`/`list_tests`/`clean`
> gains a third form for edits made outside terse; a semantic call that waited over 2 s while a build or
> test held its solution ends with `NOTE queued <n>ms ...`; and `format`/`cleanup changed=true` reformat only the lines changed
> against `HEAD` on a git tree. All from the 0.73.0 field reports.

### Fixed

- **`replace_symbol_body` lays a brace-less body out as a multi-line block.** A body passed without its
  braces was wrapped as `{ statement; }` on one line, which every gate accepted and the formatter leaves
  alone, so only a human reviewer caught it. The tool now wraps it as `{`, the statements on their own
  lines at member indent plus one, and `}` - the shape `replace_symbol` with the whole declaration already
  produced. Covered by `ReplaceSymbolBody_WithABracelessBody_LaysTheBlockOutOverSeveralLinesLikeItsSiblings`.
- **The repeat footer no longer claims `nothing was written in between` after an edit made outside
  terse.** It counted only terse's own writes, so a file deleted with `rm` between two identical
  `run_tests` calls still read as no change. The file watcher's observations now feed it too: a repeat
  after an external edit, delete or checkout ends `nothing was written through terse, but the file
  watcher reported <n> change(s) on disk since - an external edit, a delete or a checkout`. The
  `UNCHANGED` replay was never affected - its stamp already carried the watcher generations. Covered by
  `RunTests_RepeatedAfterAnEditMadeOutsideTerse_SaysTheWatcherSawItInsteadOfNothingWasWritten`.
- **A method documentation id without its parameter list resolves when exactly one overload carries the
  name.** `M:Ns.Type.Method` named a parameterless method only, so a lone `Method(int)` answered
  `SymbolNotFound` while listing itself as the only nearest candidate. It now resolves through the name
  path and says `resolved from name: <id>`; two overloads still refuse. Covered by
  `GetSymbolSource_ForAMethodIdWithoutItsParameterList_ResolvesTheOnlyOverloadAndSaysWhichIdItTook`.
- **`SymbolNotFound` and `NOT_RESOLVED` suggest the requested type's own family first.** The nearest
  list was the first three name matches across the solution, so the member on the implementing class
  could be missing from it. Members of that name on the type itself, its base types, its interfaces, and
  its implementations or derived classes now lead, then the name matches ordered by how much of the
  requested namespace they share. Covered by
  `GetSymbol_ForAnIdThatDoesNotResolve_SuggestsTheSameTypeAndItsImplementationsBeforeStrangers`.
- **The guard follows a `cd` to a directory that does not exist yet.** A `cd /tmp/x/log && grep -n ERROR
  log.txt`, where an earlier command was to create `log`, fell back to the session's working directory -
  the .NET tree - and denied the read as in-tree. The target is now followed, and a `;` after it falls
  back to the working directory, because a failed `cd` leaves the shell where it was. Covered by
  `Guard_ForARelativeOperandAfterACdToAnOutOfTreeDirectoryNotCreatedYet_JudgesItThereAndAllowsIt` and
  `Guard_ForACdThatCannotMoveTheShellOutOfTheTree_StillJudgesTheOperandInTheTree`.
- **A backslash inside double quotes is no longer a whole-command fence unless it really escapes.**
  `grep -nE "\| (ERROR|WARN)"` carries a literal backslash-pipe; only `\"`, `` \` ``, `\$`, `\\` and a
  line continuation escape inside double quotes, and nothing escapes inside single quotes.
- **A git revision carrying a brace - `stash@{0}`, `HEAD@{1}`, `@{u}` - is one opaque word.** It made the
  whole batch unrewritable as a shell brace group. A brace expansion such as `a@{b,c}` still fences.
  Covered by `Guard_ForAGitRevisionCarryingABrace_TreatsItAsOneOpaqueWordAndStripsOnlyTheReplacedPart`.

### Changed

- **The guard denies an `&&` chain carrying a replaced command whole.** Stripping a link from `a && b`
  ungated what followed it - `dotnet test && git push` ran the push - and made the exit code that of a
  different command. The denial names every segment's tool call and the allowed remainder, as other
  whole-command refusals do; `;` and newline batches are still stripped and run. Covered by
  `Guard_ForAnAndChainCarryingAReplacedLink_DeniesItWholeInsteadOfUngatingTheRest` and
  `Guard_ForASemicolonBatchCarryingAReplacedLink_StillStripsOnlyThatLink`.
- **`format changed=true` and `cleanup changed=true` reformat only the lines the working tree changed
  against `HEAD`** on a git tree, and so do both of `gate`'s reformatting steps under `baseRef=`, so a
  file whose convention Roslyn's defaults disagree with is no longer rewritten wholesale. The file is
  formatted whole and only the text changes lying wholly inside a changed line are kept; a pure deletion
  touches no line. Code fixes - an unused `using` removed - still apply to the whole file. Off a git tree
  the changed files are formatted whole, as before.
- **`format` reads `SPACE_AFTER_TYPECAST_PARENTHESES` from a ReSharper `.sln.DotSettings`** beside the
  indentation it already read, where no `.editorconfig` sets `indent_style`, so `(T) x` survives in a
  repository that spaces its casts. The ungoverned-formatting `NOTE` now ends `no ReSharper
  .sln.DotSettings beside them sets indentation or cast spacing` instead of `a ReSharper .sln.DotSettings
  is not read`, and a DotSettings that sets only the cast spacing is named as followed.

### Added

- **A semantic call that waited over 2 s while a build or test held its solution says so.** It ends
  `NOTE queued <n>ms before this call ran, while run_tests was in flight on this solution for <s>s`, so
  a slow answer is no longer charged to the tool. A wait with nothing in flight is the startup load,
  which `workspace_status` already reports, so it adds no line.
- **A `git show <ref>:<path>` piped into a quiet `cmp`, a `sha*sum` or `git hash-object --stdin` runs.**
  Only a verdict or a digest reaches the screen - `cmp -l`, `-b` and `--verbose`, which print the bytes,
  are still denied - and `read_text ref=` returns text, not bytes, so nothing here could
  answer a byte comparison. Covered by `Guard_ForARevisionReadPipedIntoAByteComparison_AllowsIt` and
  `Guard_ForARevisionReadThatStillReachesTheScreen_KeepsDenyingIt`.

## [0.73.0] - 2026-10-02

> **Response-format change (MAJOR under this project's rules; on 0.x the MINOR segment carries it).**
> Three runtime failures answer `ERROR Timeout`, `ERROR FileLocked` and `ERROR RunNotFound` instead of
> `ERROR InvalidArgument`; a `run_tests` whose build failed for some projects leads with `FAILED <project>
> did not build`; a guard denial of a non-.NET path says `judged inside the .NET tree`; a documentation
> id resolved through the name path ends `resolved from name: <id>`; `edit_text` applies a unique
> indentation-and-blank-line-insensitive match with a `NOTE`; an edit of the shipped `SKILL.md` ends its
> `changedLines=` line with the token budget; and three standing offers print once per tool per server
> process (`TERSE_OFFERS=always` restores them). The NuGet release now ships ReadyToRun RID-specific
> tool packages behind a pointer package.

### Added

- **`workspace_status tools=true` estimates the working tree's own tool schemas (I694).** In a
  workspace that declares `[McpServerTool]` methods it adds `source=<n> tools declared in the working
  tree, schema estimated HEURISTIC: <c> differ from the running server, <o> over the 1024-token cap`,
  then one `  <tool> <installed|new> -> <estimated> [OVER]` line per tool whose source name,
  `[Description]` or parameter descriptions differ from the running server, or whose estimate passes
  the cap. The estimate is the running server's measured schema frame plus the source's own text, read
  with Roslyn from constant attribute arguments, so a description edit is priced before any build; a
  tool the server does not yet advertise is priced on a fixed per-parameter frame and printed `new`. A
  workspace that declares no tool prints nothing new. The cap now lives in `TerseSharp.Core`
  (`ToolSchemaEstimate.TokenCap`) and the schema census reads it. Covered by
  `DeclaredAsync_CountsTheNameAndEveryConstantDescription_AndSkipsTheCancellationToken`,
  `Render_ForANewToolWithAHugeDescription_FlagsItOverTheCap`,
  `Render_ForAToolWhoseDescriptionGrew_PricesItOnTheInstalledFrameAndFlagsTheCap`,
  `Render_ForAnUnchangedToolUnderTheCap_ListsNothing`,
  `Render_CountsTheWorkedExampleTheServerAppends_TowardTheCap`,
  `EstimatedAsync_ForSourceThatMatchesTheInstalledSchema_ReportsNoDifference_AndAnEditAsOne` and
  `WorkspaceStatus_WithTools_InAWorkspaceThatDeclaresNoTool_EstimatesNothingFromSource`.

### Changed

- **Three runtime failures stop answering `ERROR InvalidArgument` (I696).** Each told the agent its
  arguments were wrong when they were not, so the retry it made with altered arguments could not
  succeed. Response-format change, by path: a git child killed at the 60 s deadline (`history
  contains=` pickaxe, `changed_files`, `diff_symbols`, `diff_text`) now answers `ERROR Timeout`, with
  a remedy naming `path=` and `baseRef=`; `run_tests status=` naming an id this process never issued
  now answers `ERROR RunNotFound`, with a remedy to start the run again; and an `IOException` carrying
  a Windows sharing or lock violation (HRESULT `0x80070020`/`0x80070021`) that reaches the tool
  boundary from any tool now answers `ERROR FileLocked`, not only `read_text`'s own read path. Every
  other `IOException`, and a Unix lock (raw errno HResult), still answers `InvalidArgument`. Covered
  by `Boundary_ASharingViolation_AnswersFileLockedRatherThanAnArgumentError`,
  `Boundary_AnyOtherIOException_KeepsTodaysArgumentAnswer`, `Timeout_RendersItsOwnCode_NotInvalidArgument`,
  `RunNotFound_NamesTheIdAndTellsTheAgentToRunAgain` and `RunTests_StatusOfAnUnknownId_IsRefusedWithARemedy`.
- **`.terse.json` policy no longer sizes a test class by its test count (I684).** `TERSE102`
  (`typeMethods`) counts only the methods of a type that carry no `[Fact]`/`[Theory]`/`[Test]`/
  `[TestMethod]`/`[TestCase]`-style attribute, and `TERSE101` (`methodStatements`) skips those test
  methods, whose statements are their arrange/act/assert. A test class's helpers still count, and
  cognitive complexity, nesting depth and every other rule still judge test methods - the same
  detection I654 uses for the `testMethod` naming pattern. On this repo the 3 `TERSE102` and 4
  `TERSE101` records over `ToolCensusE2ETests.cs`, `PolicyServiceTests.cs` and
  `WorkspaceRegistryTests.cs` drop to 0. Pinned by
  `Inspect_ForATestClassOverTheMethodLimit_CountsOnlyItsNonTestMethods` and
  `Inspect_ForATestMethodOverTheStatementLimit_IsNotAStatementViolation`.
- **The NuGet release ships ReadyToRun, RID-specific tool packages (I686).** `TerseSharp.<v>.nupkg`
  is now the pointer package: `dotnet tool install -g TerseSharp` resolves `TerseSharp.<rid>.<v>.nupkg`
  for `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64` and `osx-arm64`, each
  framework-dependent and precompiled with `PublishReadyToRun`, so connecting no longer JITs Roslyn:
  measured on Windows over 5 runs each, `initialize` 0.568 s -> 0.377 s and `tools/list` 0.612 s ->
  0.406 s. Any other platform installs `TerseSharp.any.<v>.nupkg`, the framework-dependent build the
  package used to be. The RID packages run through the `dotnet` host (`UseAppHost=false`), so the
  Windows shim stays `terse.exe` - an apphost entry point would have installed a `terse.cmd` shim that
  an MCP client spawning the bare `terse` command cannot start. The switch is the pack property
  `TerseRidPackages=true`, so `dotnet build`, the E2E binary at
  `src/TerseSharp.Server/bin/<Configuration>/net10.0/terse.dll` and a from-source `dotnet pack` are
  unchanged; CI and Release pack with it, fail unless all eight packages exist and the linux-x64 one
  is precompiled, and install the packed tool to prove the linux-x64 package resolves. Release pushes
  the seven RID packages first and the pointer package last, so the pointer never names a package
  NuGet has not received. Pinned by
  `TheRidSwitch_ShipsReadyToRunPackagesForEveryReleasedRidAndAFrameworkDependentFallback`,
  `TheRidPackages_RunThroughTheDotnetHost_SoTheWindowsShimStaysAnExecutable`,
  `ThePlainBuild_DeclaresNoRidProperty_SoTheE2EBinaryStaysAtBinConfigurationNet10` and
  `EveryWorkflowThatPacks_PassesTheRidSwitchWithoutNoBuildAndVerifiesEveryReleasedRid`.
- **`analyze ids=` says how many errors it filtered away (I673).** A sweep narrowed with `ids=` used to
  answer `0 diagnostics` while error-severity diagnostics in the same files sat outside the list, and
  the next build failed. When `ids=` hides N error-severity diagnostics in scope (only those on changed
  lines under `baseRef=`), the answer now carries `N error(s) outside ids= not shown - drop ids= to see
  them`. Pinned by `Analyze_WithIdsThatFilterAwayAnError_SaysHowManyErrorsItHid`.
- **`analyze` advertises `readOnlyHint` (I699).** It writes nothing to the tree (its only state is this
  server's in-memory diagnostic history), so a client that gates parallel dispatch on the hint, as
  Claude Code does, now runs it beside the reads in the same message instead of after them. `ToolCensus`
  moves it from `MutatingTools` to `ReadOnlyTools` and drops its read-only exclusion (ratchet 7 -> 6),
  and `EveryNudgedTool_IsDeclaredReadOnly` census-gates every tool on the batch-nudge allow-list as
  `ReadOnly`. Pinned by `EveryAdvertisedTool_IsClassifiedAndCarriesTheAnnotationItsClassDeclares` and
  `EveryNudgedTool_IsDeclaredReadOnly`.

### Fixed

- **`run_tests` no longer answers `0 failures  build=ok errors=0` when a project of the run failed to
  build on an analyzer error (I668).** The build-output parser accepted only upper-case diagnostic
  ids, so `error xUnit1051:` was dropped: a solution run with `tests=` reported the projects that built
  as `0 failures  build=ok errors=0 warnings=0 … exitCode=1`, and a single-project run printed `FAILED
  with no error-severity diagnostic` directly above the `error xUnit1051:` lines. Any `: error <ID>:`
  line now counts as an error whatever its id prefix - in `build`, `run_tests`, `rerun_failed` and
  `list_tests` - and a run that has results but whose build reported errors leads with `FAILED
  <project> did not build (N error(s)), so its tests did not run; the counts below cover only the
  projects that built`, followed by the errors - only unindented build-error lines count, so a failed
  test whose message quotes a compiler error does not claim the build failed
  (`RenderTest_ForAFailedTestWhoseMessageQuotesACompilerError_DoesNotClaimTheBuildFailed`).
  Response-format change on that failure path only.
  Pinned by `Diagnostics_ForAnAnalyzerIdThatStartsLowerCase_ClassifiesItBySeverity`,
  `RenderNoResults_ForAnAnalyzerErrorWithALowerCaseId_ListsItInsteadOfClaimingNoErrorDiagnostic`,
  `RenderTest_ForASolutionRunWhereOneProjectFailedToBuild_LeadsWithFailedNamingIt`,
  `BuildFailure_NamesTheProjectFromTheErrorLineOnEveryHost` and
  `BuildFailure_ForAnErrorNamingNoProject_DoesNotInventOne`.
- **A `workspace=` hint that names one worktree exactly no longer answers `AmbiguousWorkspace` when two
  worktrees of one solution are loaded (I682).** Within any one match tier (solution file name, file
  stem, root name, path substring) a workspace whose worktree name equals the hint now ranks first; a
  weaker tier never outranks a stronger one, and a tie no worktree name breaks is still refused, never
  guessed. `workspace=TerseSharp` with `TerseSharp.slnx (TerseSharp)` and `TerseSharp.slnx (oldhead)`
  loaded now resolves to the first. Pinned by
  `Tier_WhenTwoWorktreesShareTheSolutionNameAndTheHintNamesOneWorktree_RanksThatWorktreeFirst`,
  `Tier_WhenTwoWorktreesShareTheSolutionNameAndTheHintNamesNeither_KeepsThemTied` and
  `Tier_ForAHintThatIsOneSolutionsStemAndAnotherWorktreesName_StillRanksTheSolutionStemFirst`.
- **A `write_text` rolled back on a missing import names the retry it actually offers (I669).** The
  `CompileRegression` remedy said `write_text declares no usings= and no retryWith=`, while the same
  rejection ended with a `retryWith=` token that `write_text retryWith=<token> usings=[…] force=true`
  lands. It now reads `retry with usings=["<ns>"], force=true and the retryWith token below …`, and
  says that a `files=` batch holds no token, so there the directive goes in the file's own usings.
  Pinned by `WriteText_RolledBack_OffersNoParameterItDoesNotDeclare` and
  `WriteTextBatch_RolledBackOnAMissingImport_MintsNoTokenAndSaysWhereTheDirectiveGoes`.
- **An overwriting `write_text` marks its file line, not the first policy warning (I671).** The
  `overwrote existing  ` prefix was put on the first line of the response, so an overwrite whose edit
  raised a warn-level policy finding answered `overwrote existing  WARNING policy  TERSE1xx …`. It now
  sits on the `<path>  changedLines=N` line, after the warnings. Pinned by
  `Marked_PrefixesTheFileLineAfterAnyPolicyWarningNotTheFirstLine` and
  `WriteText_OverwritingAFileWithAWarnedEdit_MarksTheFileLineNotTheWarning`.
- **`analyze minSeverity=` floors the policy and dead-code records too (I675).** `TERSE1xx` policy
  records and `TERSE001` dead-code records skipped the severity filter, so `minSeverity=warning` over
  `AnalysisTools.cs` answered 8 records, all `info`. They are now filtered by the severity they print,
  and a record whose severity cannot be read is kept, not dropped. Pinned by
  `Analyze_WithAWarningFloor_DropsTheInfoPolicyAndDeadCodeRecordsItListsAtInfo`.
- **`delete_symbol`, `replace_symbol` and `replace_symbol_body` refuse a member whose only declaration
  is its type's header (I672)** - a primary constructor (`Scattered.#ctor`) or a record member the
  compiler generates (`Order.Deconstruct`). Roslyn reports the whole type declaration as that member's
  syntax, so `delete_symbol Scattered.#ctor` deleted the entire class with `errors=0 (+0)`,
  `replace_symbol` replaced the class with the constructor, and `delete_symbol Order.Deconstruct`
  deleted the record. All three now answer `ERROR InvalidArgument` naming the type and the safe call -
  `replace_symbol` on the type with its header alone and no body re-heads it and keeps every member -
  in single and `symbolIds=` batches alike. Pinned by
  `DeleteAndReplace_OnAPrimaryConstructor_AreRefusedNamingTheTypeInsteadOfEditingTheWholeType`,
  `DeleteSymbol_OnACompilerSynthesizedRecordMember_IsRefusedInsteadOfDeletingTheRecord` and
  `ReplaceSymbol_OnATypeWithAPrimaryConstructor_StillReHeadsItFromItsHeaderAlone`.
- **A hand-typed documentation id spelled with C# keywords resolves instead of answering
  `SymbolNotFound` (I695).** `M:TerseSharp.Core.Errors.FileLocked(string)` was refused, and its own
  `nearest:` line offered `…FileLocked(System.String)`, while `Errors.FileLocked(string)` resolved. When
  a `T:`/`M:`/`P:`/`F:`/`E:` id fails exact resolution it is now re-resolved through the name path: the
  prefix and any `~Return` suffix are dropped, the parameter list is kept, and an `M:` with no list means
  zero parameters. It answers only when that yields exactly one symbol of the same kind; generic arity
  or arguments, `ref`/`out`/pointer markers, explicit interface implementations and conversion operators
  keep today's refusal. Response-format change: a symbol resolved this way ends `resolved from name:
  <documentation id>` on `get_symbol`, `get_symbol_source`, `find_usages`, `find_implementations` and the
  symbol-addressed edit and refactor tools. Covered by
  `AsName_ForAMappableDocumentationId_KeepsTheQualifierAndTheParameterList`,
  `AsName_ForAnIdTheNamePathCannotProve_ReturnsNull`,
  `FindUsages_ForADocumentationIdSpelledWithAKeywordParameter_ResolvesThroughTheNamePathAndSaysSo`,
  `GetSymbolSource_ForADocumentationIdSpelledWithAKeywordParameter_PicksThatOverloadOnly` and
  `FindUsages_ForADocumentationIdTheNamePathCannotProve_KeepsRefusing`.
- **The run-batching steer no longer tells a markdown move to use `edits=[...]` (I670).** After two
  `edit_text` calls it answered `pass edits=[...] with the next 2+ in ONE call` even when the second was a
  `rows=[…] toPath=` row move, which `edits=` entries cannot carry. An `edit_text` carrying `toPath=` with
  `section=` or `rows=` now breaks the run and gets no steer; a run of single `row=` moves sharing one
  `path=` and one `toPath=` is steered to `rows=[...]`; an in-place edit and a move, or moves from
  different source files, are no longer counted as one run; `section=` without `toPath=` stays batchable
  into `edits=`. Locked by `Unbatchable_ForAnEditTextMoveTheEditsEntriesCannotCarry_SuppressesTheRunSteer`,
  `Steer_ForARowsMoveAfterAnEdit_NeverOffersTheEditsBatchThatCannotCarryIt`,
  `Steer_ForARunOfSingleRowMoves_NamesRowsRatherThanEdits`,
  `Steer_ForARowMoveAfterAnInPlaceEdit_SaysNothingBecauseOneCallCannotCarryBoth` and
  `Steer_ForRowMovesFromDifferentSourceFiles_SaysNothingBecauseRowsTakesOnePath`.
- **A covered read behind a background `&` or inside a loop is denied (I677).** `true & cat
  "src/TerseSharp.Core/Result.cs"` and `for f in src/TerseSharp.Core/*.cs; do cat "$f"; done` were
  allowed: a lone `&` was not a stage boundary, and a stage opening with `do`/`then`/`if`/`while` was
  judged by its keyword. Each `&`-separated command is now judged, a leading shell keyword is skipped,
  and a `for` body is judged with its variable expanded to the loop's list; one that names .NET source
  denies the whole command. Covered by `Guard_ForACoveredReadBehindABackgroundAmpersandOrInALoop_DeniesItWhole`
  and `Guard_ForABackgroundOrLoopThatReadsNoDotNetSource_StillAllowsIt`.
- **The guard follows a literal `cd` earlier in the command (I680, I692).** `cd <temp> && git init &&
  git diff -w` had its `git diff` stripped, and `cd <scratch>; python s.py > dump.txt; wc -l dump.txt`
  its `wc`, because every part was judged against the hook's working directory. A literal `cd`/`pushd`
  to an existing directory now moves the directory later commands in a `;`/`&&` chain are judged in; a
  `cd` to a substitution or variable, `cd -`, `popd`, a `cd` reached through `&&` once its list ends,
  and any command carrying a pipe, subshell, heredoc, backslash or background `&` keep today's answer.
  Covered by `Guard_ForACommandAfterALiteralCdOutOfTheTree_JudgesItInThatDirectory` and
  `Guard_ForACdTheGuardCannotFollow_KeepsJudgingTheWorkingDirectory`.
- **Response-format change: a shell read of a non-.NET path inside the tree is no longer called C#/.NET
  source (I692).** The reason now reads `TerseSharp guard: Bash on '<command>' names a path judged
  inside the .NET tree, which the terse-sharp MCP serves - <call>.`; a command whose operand names .NET
  source keeps `is C#/.NET source`. Covered by
  `Reason_ForATextReadOfANonDotNetPathInsideTheTree_SaysJudgedInsideTheTreeNotCSharpSource`,
  `Reason_ForATextReadNamingDotNetSource_StillCallsItCSharpSource` and
  `Inspect_ForATextReadOfAPathInsideTheTree_SaysItWasJudgedInsideTheTree`.
- **A heredoc no longer disables the earlier-assignment expansion (I681).** `S=<scratch>; cat >
  "$S/ws.sh" <<'EOF'` was denied as a write inside the tree because any `<<` skipped the I665
  expansion. The expansion now fills the command up to the end of the heredoc's opener line and leaves
  the body unparsed, so a redirect target outside the tree is allowed; a target that resolves inside
  the tree or names .NET source is still denied. Covered by
  `Inspect_ForAHeredocWriteToAVariableAssignedOutsideTheTree_AllowsIt` and
  `Inspect_ForAHeredocWriteThatStillLandsInsideTheTreeOrNamesSource_StillDeniesIt`.
- **A plain `$NAME` and a quoted heredoc no longer force a whole-command denial (I698).** 131 of 207
  whole denials in a measured week were compounds fenced for `$`, `<<`, `\`, `{` or a keyword, carrying
  unreplaced `git add`/`fetch`/`worktree`/`commit`. `$NAME`, `${NAME}` and a heredoc whose delimiter is
  quoted and whose terminator line is present are now opaque when splitting, so the batch is rewritten
  instead; an unquoted or shell-fed heredoc, one whose body holds a covered command or whose next line
  opens with an operator, one whose opener line carries `;`, `&` or `|` after the delimiter, one
  whose terminator line ends in `\r`, the dynamic `$_`, `$LINENO`, `$PIPESTATUS`, `$BASH_COMMAND`,
  `$BASH_LINENO`, `$SECONDS` and `$RANDOM`, `$(…)`, `${X:-…}`, `$1` and every backslash still deny the
  whole command, and
  a batch whose assigned variable feeds a stripped part is denied whole rather than rewritten. Covered
  by `Guard_ForABatchCarryingAPlainVariableOrAQuotedHeredoc_RewritesIt` and seven new rows of
  `Guard_ForABatchWhoseShapeCannotBeRewrittenSoundly_DeniesItWhole`.
- **`edit_text` applies an anchor that matches only once indentation and blank lines are ignored
  (I679).** It used to refuse with `it matches once indentation and blank lines are ignored`, costing a
  `read_text verbose=true` and a retry per anchor pasted from a dedented payload. When exactly one such
  match exists and the file's block is at least as deep as the anchor, it lands: `newText` is
  re-indented by the difference and the answer says `NOTE oldText matched ignoring indentation and blank
  lines`, because blank lines inside the matched block are replaced along with it. Several such
  matches answer `oldText matched N times ignoring indentation and blank lines` and take
  `occurrence=`. A re-indented match no longer lands `newText` at the anchor's own shallower depth when
  every line of it shared the anchor's leading whitespace. Response-format change: the new NOTE, the
  count suffix, and a reworded remedy for a match that starts mid-line or sits shallower than the
  anchor. Covered by `EditText_ForAnAnchorWithoutTheFilesBlankLines_AppliesTheOnlyLooseMatchAndReindents`,
  `EditText_ForAnAnchorMatchingTwiceIgnoringIndentation_IsRefusedNamingTheCount`,
  `EditText_ForANewTextAtTheDedentedAnchorsOwnDepth_ReindentsItToTheFile`,
  `EditText_WithAnOldTextThatOnlyMatchesDedented_AppliesTheOnlyLooseMatchAndAShallowerFileStillRefuses`,
  `Find_ForAnAnchorWithoutTheBlankLinesItSpans_MatchesLooselyWithTheBlocksIndent` and
  `Find_ForAnAnchorDeeperThanTheFile_DoesNotMatchLoosely`.
- **`edit_text force=true` edits an absolute path outside every workspace root (I688)**, as `write_text
  force=true` already writes one. It is tagged `outside-workspace  <path>`, not compile-gated, and
  covers `edits=` entries too; without `force=true` the refusal names `force=true`. A relative path that
  climbs out of the root is still refused `OutOfWorkspace`. Measured: 14 such refusals in one week.
  Covered by `EditText_WithForceAndAnAbsolutePathOutsideEveryRoot_EditsItAndSaysSo`.
- **An `edit_text` or `write_text` on the shipped `SKILL.md` ends its `changedLines=` line with
  `budget=27200 used=N left=M` (I693)**, or `over=N` past the budget - the estimator `read_text
  tokens=true` and `TheShippedSkill_StaysWithinItsTokenBudget` use - on the condensed success line, the
  `dryRun` diff and an `edits=` batch's summary. Response-format change on that one path only. Covered by
  `EditText_OnTheShippedSkillPath_EndsItsSuccessLineWithTheBudget` and
  `Trailer_OnTheShippedSkillOnly_RendersTheBudgetOnTheSameLine`.
- **The `PostToolBatch` nudge is now a controlled experiment (I697).** `terse guard --post-batch` holds
  out the half of eligible batches (one call, a read-only terse tool) whose `tool_use` id hashes odd -
  the first byte of its UTF-8 SHA-256 - and injects nothing for them; the other half is nudged exactly
  as before. Every eligible batch is appended to `~/.terse/batch-nudge.log` (`TERSE_HOME` honoured) as
  `<utc> <tool_use_id> nudged|held`, `-` when the payload carried no usable id, so the next session
  scan compares nudged and un-nudged next messages directly. A log that cannot be written is skipped;
  the hook still answers and exits 0. The hook command is unchanged, so no reinstall is needed. Covered
  by `IsHeldOut_IsTheParityOfTheFirstSha256ByteTheScanRecomputes`,
  `IsHeldOut_SplitsToolUseIdsIntoTwoHalves`, `Classify_ForAHeldOutToolUseId_DecidesHeldAndInjectsNothing`,
  `Classify_ForABatchWithNoUsableToolUseId_NudgesAndRecordsItUnidentified`,
  `RunAsync_ForAnEligibleBatch_LogsItsArmAndNudgesOnlyTheNudgedHalf` and
  `RunAsync_WhenTheLogCannotBeWritten_StillNudgesAndExitsZero`.
- **After an idle drop, the first semantic call warms the rest of the solution in the background once
  it has answered (I667).** Before, every later call paid for the projects it happened to reach, and 84
  of 112 slow `search_symbols` calls in a week carried `(K more of T projects, C compiled now; after
  drop #D)`. Warming realizes one project at a time in dependency order, never starts on the idle sweep
  or while memory is past the 60 % threshold (the next semantic call retries), and is cancelled by the
  next drop and by unload. The triggering call's own `compilations=` note is unchanged: it is counted
  before the warm-up starts. No response format changes. Covered by
  `Warm_OnTheFirstSemanticCallAfterADrop_RealizesEveryProjectInTheBackgroundOnce`,
  `Warm_WithNoDropSinceTheLastSemanticCall_StartsNothing`,
  `Warm_AfterAResolveThatCannotReRealizeCompilations_StartsNothing`,
  `Warm_UnderMemoryPressure_StartsNothingUntilACallFindsThePressureGone`,
  `DropCompilations_WhileWarming_LeavesTheNewSolutionUncompiled`,
  `Unload_WhileWarming_EndsTheWarmingWithoutThrowingAndRefusesANewOne`,
  `WithWorkspaceAsync_OnTheFirstSemanticCallAfterADrop_WarmsEveryProjectOnceItHasAnswered` and
  `WithWorkspaceAsync_AfterADropUnderMemoryPressure_AnswersWithoutWarming`.
- **While the startup preload is still loading, the text, file and git tools answer at once (I689).**
  `find_files` (single glob, not `tracked=`), `search_text`, `search_regex`, `changed_files`, `history`
  and `diff_text` answer from the preload solution's directory, byte-identical to the answer after the
  load, instead of waiting up to ~45 s on a large solution - when no workspace is loaded yet and
  `workspace=` is empty or names that solution or its directory. `workspace_status guard=` is
  answered at once too; `workspace_status` itself and the semantic tools still wait for the load,
  because a first status call is how an agent - and 14 E2E tests - wait for one. Covered by
  `RootOnlyTools_WhileThePreloadIsRunning_AnswerWithoutWaitingAndAsTheLoadedWorkspaceWould`,
  `WorkspaceStatus_WhileThePreloadIsRunning_JudgesAGuardAtOnceAndWaitsForTheStatus` and
  `WithRootAsync_WhenAnotherWorkspaceIsNamedOrThePreloadFinished_TakesTheLoadedPath`.
- **A standing offer prints once per tool per server process, not on every call (I700).** A 1-week
  scan counted the `containers=true names …` line on 296 `search_text`/`search_regex` answers (23
  tokens each; the next search used `containers=` after 63 of 280), `read_text`'s `condensed=true …`
  marker on 220 (22 tokens), and complete-listing ` - narrow with …` offers on ~540 more answers that
  were acted on in under 10 % of cases. The `condensed=true` marker stays on every condensed read - it
  is a caveat about altered payload, not an offer. Each offer - the containers line, `get_file_outline`'s `N members -
  narrow with contains=` and the ` - narrow with …` tail of a complete listing of 25+ records - is now
  printed on a tool's first answer that carries it and omitted afterwards; the memo is a typed offer
  entry in `ResponseBuilder`, so no record or payload text is ever matched or edited. Every real
  truncation steer (`N/T … truncated - … NOT shown - narrow with …`) still prints on every call, and
  `verbose=true` always prints every offer. `TERSE_OFFERS=always` keeps them on every call - for a
  client whose subagents share one server process. Response-format change. Pinned by
  `EveryStandingOffer_IsPrintedOncePerToolPerProcess_AndEveryTruncationSteerOnEveryCall`,
  `Offer_WhenRemembered_IsPrintedOnTheFirstResponseOfEachToolAndOmittedFromItsNext`,
  `Offer_UnderVerbose_IsAlwaysPrintedAndDoesNotSpendTheFirstShowing`,
  `Summary_OfACompleteListing_AdvertisesItsNarrowingParameterOncePerTool`,
  `Summary_WhenTruncated_StillNamesItsNarrowingParameterOnEveryResponse`,
  `Offer_ForConcurrentResponsesOfOneTool_IsPrintedExactlyOnce` and
  `Once_IsTheDefaultAndOnlyAlwaysTurnsItOff`.

## [0.72.0] - 2026-10-01

> **Response-format change (MAJOR under this project's rules; on 0.x the MINOR segment carries it).**
> `run_tests DETACHED` and `run_tests RUNNING` end `next: run_tests status="<id>" waitSeconds=3600 before
> ending the turn - no notification arrives when a detached run finishes; ...` instead of a poll hint.
> New parameter: `run_tests waitSeconds`.

### Added

- **`run_tests status="<id>" waitSeconds=<n>` waits for a detached run's verdict** - up to `n` seconds (0-3600; `0`, the default, still answers at once), returning the moment the verdict lands, and `RUNNING` when the wait runs out or the call is cancelled, neither of which stops the run. Nothing notifies a client when a detached run finishes, so a `status=` poll was the only way to learn the verdict - and a field session ended its turn twice "waiting for its notification" of a detached run, sitting idle 21 minutes and then 2.5 hours until the user prompted it. A waiting `status=` call is one the client itself can move to the background and notify on, as Claude Code does past 120 s. `waitSeconds=` without `status=` is refused naming `status=` rather than silently ignored. Pinned by `RunTests_DetachedThenStatusWithWaitSeconds_AnswersTheVerdictInOneCall_AndTheDetachedAnswerSaysNothingNotifies`, `RunTests_WaitSecondsWithoutStatus_IsRefusedNamingStatusInsteadOfStartingARun`, `Status_WithAWait_AnswersTheVerdictTheMomentTheRunFinishes`, `Status_WhenTheWaitRunsOutFirst_AnswersRunning_AndTheRunStillLands` and `Status_WhenTheWaitingCallIsCancelled_AnswersRunningWithoutStoppingTheRun`.

### Changed

- **`run_tests DETACHED` and `RUNNING` say that nothing notifies a detached run, and name the waiting call.** Both used to end with a poll hint - `RUNNING` with `the run finishes without being polled`, which read as a promise that the verdict would arrive by itself. They now end `next: run_tests status="<id>" waitSeconds=3600 before ending the turn - no notification arrives when a detached run finishes; that call answers the moment the verdict lands, and a client that backgrounds a long call notifies you when it returns; pass a shorter waitSeconds if your client times out long calls`. The `run_tests` description says nothing notifies a detached run, and README, NUGET_README and SKILL.md steer a client that backgrounds long calls itself to a plain `run_tests`, which that client does notify on, keeping `detach=true` for clients that do not. The `run_tests` schema stays under its 1 024-token cap (1 008) by tightening its wording - the UNCHANGED sentence, the `test`/`filter` parameter boilerplate and two `Default false.` tails; no fact was dropped. Pinned by `StartAndRunning_SayNoNotificationArrives_AndNameTheWaitingCall`.

## [0.71.1] - 2026-10-01

### Changed

- **The MCP connection no longer waits for the solution to load.** `tools/list` used to await the whole workspace preload before it could narrow the advertised surface, so on a large solution the client sat at "connecting" for the entire MSBuild load - measured on a 132-project, 33 050-document solution: `initialize` 0.59 s, `tools/list` **43.6 s**, past Claude Code's default connection timeout. While the preload runs, `tools/list` now answers from a file-kind scan of the solution's directory - the same `.xaml`/`.razor`/`.resx` test the loaded index applies, stopping at the first file of each kind - and the post-load answer, which also asks whether the Razor generator ran, sends `notifications/tools/list_changed` only when it differs from what the scan advertised. Same solution: `tools/list` **0.61 s**, of which the scan is ~35 ms. A solution directory that no longer exists advertises every family rather than claiming none; a subdirectory the scan may not read is skipped, exactly as the loaded index skips it. Pinned by `ToolsList_WhileTheWorkspaceIsStillLoading_AnswersFromAFileScanInsteadOfWaitingForTheLoad` (a fixture whose design-time build stalls 90 s), `ServedAsync_WhileThePreloadIsRunning_AnswersTheFileScanWithoutWaitingForTheLoad`, `Preload_WhenTheLoadedSurfaceDiffersFromTheScan_AnnouncesTheToolListMoved`, `Preload_WhenTheLoadedSurfaceMatchesTheScan_AnnouncesNothing`, `Scan_OverEachFixture_AgreesWithTheAnswerTheLoadedIndexGives`, `Scan_OfADirectoryThatDoesNotExist_AdvertisesEveryFamilyRatherThanClaimingNone` and `Scan_SkipsMarkupInsideExcludedDirectoriesAndSessionState`.
- **The workspace path index walks the tree in one pass per directory.** Each directory is enumerated once, files and subdirectories together, and a symlinked directory is recognised from the enumeration's own attributes instead of one extra attribute query per subdirectory; the order is unchanged, so `find_files` and `search_text` list exactly what they listed before. Measured on a 55 581-file tree: **2.6-3.1 s -> 1.0-1.2 s** for every cold or rebuilt index, the first after a load included. Pinned by `Build_UnderClaude_KeepsTheAuthoredFoldersAndDropsTheSessionState` beside the existing `PathIndexTests`.

## [0.71.0] - 2026-09-29

> **Response-format change (MAJOR under this project's rules; on 0.x the MINOR segment carries it).**
> `changed_files` marks a `D` row whose file is still on disk `D (untracked on disk)`; a condensed
> `read_text` says `condensed=true ...` under its summary; a multi-project `run_tests` verdict built first
> carries `buildMs= testMs=` and measures `concurrency=` over the test phase; a timed-out run with no
> result says whether it was `still BUILDING`; `load_workspace`'s cold note says how long compilations
> are kept; a pathless `history`/`changed_files`/`diff_text` answered with several workspaces loaded ends
> `workspace=<name> (<worktree>) - N are loaded and this one holds the server's working directory`;
> `move_type_to_file` of a file's only type ends `deleted  <old path>`; `write_text`'s drop warning reads
> `the file on disk held just before this write`. New parameters: `changed_files ignoreWhitespace`,
> `diff_text ignoreWhitespace`/`unified`; `.terse.json` gains a `build` section.

Every item below comes from one field report (a 149-project solution, two sessions, 2026-09-28/29).

### Added

- **`changed_files ignoreWhitespace=true` and `diff_text ignoreWhitespace=true` / `unified=<n>`** - `git diff -w` and `git diff -U<n>` as parameters. A whitespace-only or line-ending-only change drops out of the listing and produces no hunk, so `0 lines` proves a change is whitespace alone; `unified=0` gives the `-U0` hunks a patch filter needs, and a count outside `-1..1000` is refused by name. The guard routes `git diff -w` and `-U<n>` to the tool that declares those parameters - `changed_files` for a counting diff, `diff_text` otherwise, never `diff_symbols` (`Routing_ForAWhitespaceOrContextDiff_NamesTheToolThatDeclaresThoseParameters`). An in-place edit of `.terse.json` now moves the run stamp, so neither a `build`/`run_tests` default nor a policy change is answered from an `UNCHANGED` replay (`Classify_ForATerseConfigFile_ReturnsFilesSoAnInPlaceEditMovesTheRunStamp`, `Analyze_AfterATerseJsonIsRewrittenInPlace_RunsAgainInsteadOfReplayingUnchanged`). Pinned by `ChangedFiles_WithIgnoreWhitespace_DropsAFileWhoseOnlyChangeIsWhitespace`, `DiffText_WithIgnoreWhitespaceAndUnified_AnswersTheHunksGitDiffWIAndU0Give` and `DiffText_WithAnUnifiedCountOutOfRange_IsRefusedByName`.
- **`.terse.json` `build` section.** `{"build": {"configuration": "Debug", "projects": {"Bootstrapper.Tests": "Debug"}}}` supplies the configuration a `build`, `run_tests` or `list_tests` call omits - per project by name, else the section's own default; a `projects=` batch uses a per-project value only when every entry agrees. The verdict's first line then ends `configuration=Debug (.terse.json)`, so an implicit configuration is never invisible. A solution whose tests need an explicit `-c Debug` no longer fails 3 of 5 in `OneTimeSetUp` when the call forgets it. Pinned by `For_AProjectTheFileNames_AnswersItsOwnConfigurationAndAnyOtherTheDefault`, `For_ABatchWhoseProjectsAgree_AnswersTheirConfigurationAndOneThatDisagreesTheDefault`, `Parse_ANearerFile_OverridesOnlyTheSettingsItNames`, `Parse_AFileWithoutAUsableBuildSection_KeepsTheSeed` and `Configured_MarksTheFirstLineOfTheVerdictAndLeavesTheRestUntouched`.

### Changed

- **Compilations are released only once the SERVER has served no call for `--idle-minutes`**, not once one workspace went unused that long. A second workspace kept for per-commit verification was dropped after 4-19 minutes while the session was busy in the first, and the next call paid 30-73 s to realize it again - past the client's 120 s foreground limit more than once. Every tool call is now counted in flight, a sweep drops nothing while one is running or one ended inside the window, and memory pressure still releases a non-MRU workspace after a minute as before. `load_workspace`'s cold note now says `kept until the server serves no call for 15m, then released - --idle-minutes=0 or TERSE_IDLE_MINUTES=0 keeps them`. Pinned by `DropIdleCompilations_WhileACallIsBeingServedOrWasServedWithinTheWindow_DropsNothing` and `LoadWorkspace_WhileCompilationsAreCold_SaysHowLongTheyAreKept`.
- **`resx_files`, `resx_get`, `resx_find` and `resx_validate` no longer wait on the workspace sync.** They read resource files, not the compilation, yet resolved the workspace as a semantic call - so a pending project reload ran first, and a prefix lookup on a 148-project solution went to the background past 120 s.
- **A multi-project `run_tests` verdict built first splits its wall clock**: `elapsedMs=216000 buildMs=204300 testMs=11700`, and `concurrency=` is now summed test time over the TEST phase, so a slow build no longer reads as `concurrency=0.1x`. Pinned by `RenderTest_ForABatchWhoseBuildTookMostOfTheWallClock_SplitsBuildAndTestTimeAndMeasuresConcurrencyOverTheTests`.
- **A `run_tests` that timed out with no result says which phase it was in**: `- still BUILDING: no test run had started, so no test hung; a retry reuses what this run already compiled`, or `- tests were running when the deadline hit`, judged from the test host's own start lines; a run that built nothing (`noBuild=true`, or a batch built beforehand) says `the build had finished but the test host printed no start line` instead (`RenderNoResults_ForATimedOutRunThatBuiltNothing_NeverClaimsItWasStillBuilding`). Pinned by `RenderNoResults_ForARunThatTimedOutBeforeAnyTestStarted_SaysItWasStillBuilding` and `RenderNoResults_ForARunThatTimedOutWhileTestsRan_SaysTestsWereRunning`.
- **`read_text` says when it condensed a range**: a non-verbose read that dropped blank lines, and was not clipped (a clipped read already ends with its `next: startLine=` steer), carries `condensed=true - blank lines dropped, a number shown only after a gap; verbose=true numbers every line` under its summary, so the numbering is never mistaken for an unstable format. Pinned by `ReadText_OfACSharpRangeWithBlankLines_SaysItIsCondensedAndAVerboseReadDoesNot`.
- **`write_text`'s drop warning names what it compared**: `WARNING this overwrite drops N declaration(s) the file on disk held just before this write: ...` - the file is read from disk at the write, so a warning after an IDE rewrote the file is about the IDE's version, not a stale snapshot.
- **The guard no longer denies what no tool can do.** A git read whose stdout is redirected to a FILE - `git diff -U0 -- dir > sel.patch`, `git show <ref>:<path> > old.md` - is allowed, because nothing here writes a patch or a revision to a file and the output never reaches the context; only a redirect into .NET source inside the tree is still denied. A diff flag no tool serves - `-b`, `--ignore-space-change`, `--ignore-space-at-eol`, `--ignore-cr-at-eol`, `--ignore-blank-lines`, `--check`, `--binary`, `--full-index`, `--word-diff`, `--color-words` - is allowed. `.git/` internals (`ls .git/rebase-merge`, `cat .git/rebase-merge/done`) are never solution source. On Windows a Git-Bash `/tmp/...` path is judged as `%TEMP%` and `/c/...` as `C:\...`, and any other drive-less POSIX path as outside the tree, so `cat /tmp/mine.md` runs (closes I676). A shell read's `Call this instead:` now names `read_text path=<its file>` - or `search_text` only for `grep`/`rg`/`findstr` - instead of `search_text query="<the whole awk script>"`. Pinned by `Inspect_ForAGitReadWhoseOutputIsRedirectedToAFileOutsideTheSource_AllowsItBecauseNoToolWritesAPatch`, `Inspect_ForAGitReadThatStillReachesTheContextOrWritesSource_StillDeniesIt`, `Inspect_ForAGitDiffFlagNoToolServes_AllowsIt`, `Inspect_ForAGitDiffIgnoringWhitespace_RoutesToTheToolThatNowTakesIgnoreWhitespace`, `Inspect_ForATextReadOfGitInternals_AllowsItBecauseTheyAreNotSolutionSource`, `Inspect_ForAGitBashTempPath_AllowsItOnEveryOperatingSystem`, `Inspect_ForAGitBashDrivePathIntoTheTree_DeniesItOnWindowsWhereItNamesTheTree` and `Routing_ForAnAwkScriptOverATreeFile_NamesReadTextOnThatFileInsteadOfTheScriptAsAQuery`.

### Fixed

- **A workspace loaded from a `.csproj` edits and builds the projects it references.** Its root is the project folder, so `edit_text` on a file of a referenced project answered `OutOfWorkspace` and `build project=<absolute path>` needed the project's name. Every path under a loaded project's directory now belongs to the workspace, those directories are watched like the root (one that cannot be watched is skipped rather than degrading the root's watcher), and an absolute path naming a loaded project resolves. Pinned by `EditText_InAWorkspaceLoadedFromACsproj_EditsAFileOfTheProjectItReferences`, `Analyze_InAWorkspaceLoadedFromACsproj_SeesAnotherProcessRewriteAReferencedProjectsFile`, `ResolveProject_ForAnAbsolutePathToALoadedProjectOutsideTheRoot_ResolvesItInsteadOfRefusingIt` and `ResolveProject_ForAnAbsolutePathOutsideTheRootThatNoLoadedProjectNames_StillRefusesIt`.
- **A `git checkout` inside a loaded worktree reloads it.** The HEAD file read at load is compared on every semantic call - one stat, and one small read only when its stamp moved - so a checkout the watcher cannot see (watcher off, or files outside the watched root) no longer leaves `SymbolNotFound` for a type the new commit declares. Pinned by `SearchSymbols_AfterACheckoutMovesHeadWithTheWatcherOff_ReloadsAndFindsTheTypeTheNewCommitAdds`.
- **An `UnresolvedAnalyzerReference` is dropped from the solution even when its file exists by now.** Only references whose path was missing were dropped, so one resolved later by a checkout or a build survived and `rename_symbol` threw `InvalidOperationException: Unexpected value 'Microsoft.CodeAnalysis.Diagnostics.UnresolvedAnalyzerReference'`. Pinned by `Rebound_ForAnUnresolvedAnalyzerReferenceWhoseFileNowExists_DropsIt`.
- **`AmbiguousWorkspace` only when the answer depends on the workspace.** A `write_text` to an absolute path outside every root, single or `files=[...]`, uses the workspace holding the server's working directory, else the most recently used one; `history`, `changed_files` and `diff_text` given no path or `workspace=` answer from the workspace holding the server's working directory and name it. Pinned by `WriteTextAndHistory_WithTwoWorkspacesLoadedAndNoHint_AnswerInsteadOfAmbiguousWorkspace`.
- **A workspace is recognized through a symlinked ancestor (closes I678).** `PathBoundary.RealPath` resolved only the file's immediate parent, so on macOS - where `/var/folders/...` is `/private/var/folders/...` - a `load_workspace reload=true` discovered from the server's resolved working directory registered a SECOND workspace for the same solution, and the working-directory choice above missed its own workspace; both answered `AmbiguousWorkspace` on the macOS CI leg only. Every ancestor directory is now resolved - never the solution file itself, since a symlinked `.slnx` is a different workspace whose projects MSBuild resolves from the link's own directory - and the working-directory choice ranks nested roots by their resolved spelling. Pinned by `RealPath_ThroughALinkedAncestorSeveralLevelsUp_ResolvesToTheTargetSpelling`, `RealPath_ForASymlinkedSolutionFile_KeepsTheLinksOwnDirectoryBecauseMsBuildResolvesProjectsFromThere` and, on macOS, by `FindUsages_OfAnInternalConstructorCalledFromATestFileCreatedAfterTheLoad_CountsTheTestCaller` and `WriteTextAndHistory_WithTwoWorkspacesLoadedAndNoHint_AnswerInsteadOfAmbiguousWorkspace`, both observed red there.
- **`write_text files=[...]` applies `force` per entry outside the workspace**, exactly as a single `write_text force=true` does, instead of refusing the batch with `OutOfWorkspace`. Pinned by `WriteText_AFilesBatchOutsideEveryRootWithForce_WritesEveryEntryLikeASingleWrite`.
- **`move_type_to_file` keeps the moved type's trivia and leaves no stub.** The new file was built through `NormalizeWhitespace`, which removed every blank line, and the old file was left as a lone `namespace X;`. A file's ONLY type now moves the file whole - text, trivia and all - and the old file is deleted (`deleted  <old path> - the type was its only declaration`); one of several types keeps its own text under the file's usings and namespace, and file-level attributes stay in the old file. Undo cannot restore a file moved whole, so that move drops the undo history - every earlier snapshot too, so undo never silently reverts an older, unrelated edit instead (`UndoLastChange_AfterAnEditThenASoleTypeMove_RevertsNeitherAndSaysWhy`) - and `undo_last_change` answers `nothing to undo - N snapshot(s) were dropped after move_type_to_file moved <old> whole, which undo cannot restore - move the type back with move_type_to_file` instead of claiming a revert that restored nothing. Pinned by `UndoLastChange_AfterASoleTypeMove_SaysItCannotRestoreTheFileInsteadOfClaimingItDid`, `MoveTypeToFile_ForTheOnlyTypeOfAFile_MovesTheFileWholeAndLeavesNoStub` and `MoveTypeToFile_ForOneOfTwoTypes_KeepsTheBlankLinesBetweenItsMembers`.
- **`changed_files` no longer calls a file that is still on disk deleted.** Against a `baseRef` or with `untracked=false`, a file git no longer tracks but the base held listed as `+0 -N  D`; it now reads `D (untracked on disk)` - only when a commit or the index is compared with the working tree (never for an `A..B` range, where the file's presence now proves nothing), and only when the file exists under that exact spelling, so a case-only rename on Windows or macOS keeps its plain `D`. Also pinned by `ChangedFiles_OverARangeWhoseDeletedFileIsTrackedAgainNow_KeepsThePlainD` and `ChangedFiles_ForACaseOnlyRename_KeepsThePlainDOfTheOldSpelling`. Pinned by `ChangedFiles_ForAFileUntrackedOnDiskThatTheBaseHeld_SaysSoInsteadOfCallingItDeleted`.
- **`history` names the ref git could not resolve.** `baseRef=desktop/dev..HEAD` answered `git exited 128: fatal: bad revision` with a remedy about the repository; it now says `'desktop/dev' is not a local branch, tag or commit; only the remote-tracking 'origin/desktop/dev' exists` with `remedy: pass origin/desktop/dev in place of desktop/dev`, or that the ref names nothing at all. Pinned by `History_WithABranchOnlyTheRemoteTrackingRefHolds_SuggestsTheOriginSpelling`, `History_WithARefThatNamesNothing_NamesTheMissingRefInsteadOfBlamingTheRepository` and `RangeEnds_SplitsARevisionRangeIntoTheRefsGitMustResolve`.
- **`find_usages` in a workspace loaded from a `.csproj` says what it did not search.** A report of `1 usages in 1 files` for an internal constructor a test file called could not be reproduced in a solution load - a caller in a test file created after the load is counted (`FindUsages_OfAnInternalConstructorCalledFromATestFileCreatedAfterTheLoad_CountsTheTestCaller`), and so is one reaching it through an MSBuild `<InternalsVisibleTo>` item with no `obj/` - but a project load never contains the test project that calls it, so its count was complete for that load and silent about the rest. It now ends `scope=project load - only the N project(s) X.csproj pulls in were searched; a caller in any other project, a test project included, is not counted - load the .sln/.slnx for the whole answer`. Pinned by `FindUsages_InAWorkspaceLoadedFromACsproj_SaysCallersOutsideTheLoadAreNotCounted`.

## [0.70.0] - 2026-09-26

> **Response-format change (MAJOR under this project's rules; on 0.x the MINOR segment carries it).**
> A steer or identical-call note is now merged into the payload's last text block after one line break
> instead of being sent as its own block. `build`/`run_tests` add `NOTE re-ran: stamp moved <what> a->b`
> when a remembered call re-runs; a semantic call that compiles more projects adds
> `compilations=realized in Nms (K more of T projects, C compiled now)`; `write_text` answers
> `ERROR Transient ... landed=<paths>` when the build host dropped a write that already landed;
> `terse call` writes `timing loadMs= callMs=` to stderr; `read_text tokens=true` on the shipped skill
> ends `budget= used= left=`. `.terse.json` naming judges test methods by a new `testMethod` key and
> `const` locals by `constant`; `rerun_failed` keeps a failure until a run passes it; the guard expands
> variables assigned earlier in a command (and now denies `F=src/X.cs; cat "$F"`).

### Changed

- **Response format: a semantic call that compiles projects no earlier call had compiled now says so, even when others were already compiled (I659).** The `compilations=realized` note was timed only when the workspace held no compilation at all, so after a cold load or an idle drop the first narrow call (`get_file_outline`, `get_symbol_source`) took it, and the wide `search_symbols` that then compiled every other project paid its seconds silently - 38 of 84 slow warm `search_symbols` calls in the I642 scan carried no note. Projects are now counted before and after each call on the snapshot it ran on, and a call that grew them appends `compilations=realized in Nms (K more of T projects, C compiled now)`, with `; after drop #D` once an idle drop released them. The one-off `(once per load, not per call)` form is kept for a call that compiles the whole solution from cold, and a call that compiles nothing new stays note-free. The background re-warm the row also proposed is not built (I667). Pinned by `SearchSymbols_ThatReachesAProjectNoEarlierCallCompiled_SaysHowManyMoreItRealized`, `Grew_OnAPartialRealization_SaysHowManyMoreOfHowManyProjectsAreCompiledNow` and `RealizedProjects_CountsOnlyTheProjectsWhoseCompilationWasBuilt`.

- An E2E test now locks the `delete_symbol symbolIds=` exclusion for a reference that sits inside another member of the same batch (I661). A temporary probe declares a private helper whose only caller is an unused public member: deleting the helper alone is refused (`'OnlyEntryCalls' still has 1 usages`), and deleting both in one batch lands, helper first. No tool, parameter, default or response format changed. Pinned by `DeleteSymbol_WithSymbolIdsWhereOneIsReferencedOnlyInsideAnother_DeletesBothAsOneEdit`.

- **`terse call` reports where its time went (I655).** After the answer, the one-shot probe writes one `timing loadMs=N callMs=N` line to **stderr**: `loadMs` is the `--workspace` load (0 when it is omitted - an auto-discovered load then lands in `callMs`), `callMs` is the tool invocation alone, including the first compilation a semantic tool triggers. stdout stays the tool's answer byte for byte, and a call refused before the tool runs prints no timing line. A before/after of one tool now compares `callMs` instead of a wall clock the MSBuild load dominates. Pinned by `Call_WithAWorkspace_ReportsLoadAndCallTimeOnStandardErrorAndLeavesTheAnswerUntouched`, `Call_WithoutAWorkspace_ReportsZeroLoadTime`, `Call_RefusedBeforeItRuns_ReportsNoTiming` and `ToString_TruncatesBothPhasesToWholeMilliseconds`.

- **`.terse.json` naming judges a test method by its own `testMethod` pattern, which accepts Method_Scenario_Outcome by default (I654).** A method carrying `[Fact]`, `[Theory]`, `[Test]`, `[TestMethod]`, `[DataTestMethod]` or `[TestCase]` (bare, namespace-qualified or with the `Attribute` suffix) was held to the `method` pattern `^[A-Z][A-Za-z0-9]*$`, so `analyze ids=TERSE107` over this repo's unit tests returned 1 289 records and an end-of-task sweep buried the one actionable finding among ~120. The new naming key `testMethod` defaults to `^[A-Z][A-Za-z0-9]*(_[A-Za-z0-9]+)*$`; a custom `method` pattern no longer applies to test methods - set `testMethod` to hold them to a stricter one. A `const` local is judged by the `constant` pattern like a `const` field, instead of the camelCase `local` one: after the test-method change the 21 records left on this repo's unit tests were all PascalCase `const` locals. Pinned by `Inspect_ForAPascalCaseConstLocal_JudgesItByTheConstantPattern`, `Inspect_ForATestMethodNamedMethodScenarioOutcome_IsNotANamingViolation`, `Inspect_ForAMethodWithUnderscoresAndNoTestAttribute_IsStillANamingViolation`, `Parse_WithATestMethodNamingPattern_ReplacesOnlyTestMethods` and `WriteText_WithAMethodScenarioOutcomeTestName_PassesNamingOnlyWhileItCarriesATestAttribute`.

- **`rerun_failed` keeps a remembered failure until a run passes it (I650).** Every `run_tests` call used to replace the remembered failure list with its own result, so a narrower green `run_tests test=` answered the next `rerun_failed` with `no failing test is remembered` and cost a full re-run of the red suite. A run now removes only the remembered failures its trx reports as passed, adds its own failures when it ran the same target under the same configuration, target framework and properties, and replaces the list only when it failed under another target or scope, or ran in another workspace. A run whose build failed no longer empties the list, and a green unfiltered run of the same target and scope that reported tests replaces it (never a failed build, a `projects=` subset or a `changed=true` narrowing), so a failure whose test was deleted is forgotten (`After_AGreenUnfilteredRunOfTheSameTargetThatNoLongerContainsTheFailure_ForgetsIt`). The refusal's remedy now reads `a remembered failure is forgotten only once a later run passes it`. Pinned by `RerunFailed_AfterANarrowerGreenRun_StillReplaysTheWiderRunsFailures`, `Remember_AGreenRunThatNeverRanTheRememberedFailure_KeepsIt` and `After_ARedRunOfTheSameTargetAndScope_UnionsItsFailuresWithTheOutstandingOnes`; the test that pinned the overwrite is replaced by `Remember_AGreenRunThatPassedTheRememberedFailure_LeavesNothingToRerun`.

- **Response format: `build` and `run_tests` name what moved when they re-run a call they remember (I663).** A repeat of a call that already answered green, re-run instead of replayed as `UNCHANGED` because the run stamp moved, now ends with one line `NOTE re-ran: stamp moved <component> <before>-><after>` - the component is `pulse`, `loaded`, `LoadedUtc`, `generations` or `workspace`, e.g. `NOTE re-ran: stamp moved generations 41->42`. It never appears on the first run of a key, on `force=true`, or on a replay, and it is unconditional: the v0.69.0 release run failed on a replay miss whose cause only `TERSE_UNCHANGED_TRACE=1` could have named, and CI does not set it. That variable still adds its `memo:` line. Pinned by `RunTests_RepeatedAfterAnExternalEditTheWatcherHasNotDrained_RunsAgainInsteadOfReplayingStale`, `RerunNote_ForARememberedKeyWhoseGenerationsMoved_NamesTheComponentInOneLine` and `Named_WhenOnlyTheGenerationsMoved_NamesGenerationsWithBothCounts`.

### Added

- **`read_text tokens=true` on the server's own `src/TerseSharp.Server/Assets/SKILL.md` ends with `budget=27200 used=N left=N`** (or `over=N`), the exact number `TheShippedSkill_StaysWithinItsTokenBudget` asserts, now read from one Core constant `SkillBudget.Tokens`. A skill trim is sized in one call instead of a build plus an E2E run per attempt. Covered by `ReadText_WithTokensOnTheShippedSkill_AnswersTheBudgetThisCensusEnforces` and `Stamp_CountsTheSkillAsCiChecksItOut_IgnoringCarriageReturns`. (I662)

### Fixed

- **The file watcher no longer writes an absorbed external edit over a newer one (I653).** `MSBuildWorkspace.TryApplyChanges` writes every changed document to disk, and `WorkspaceSync` checked each absorbed path's stamp once, before an async rebase and two lock waits - so a concurrent server over the same tree, a `--read-only` one included, could revert another process's later write with the text it had absorbed. The stamps are now re-checked inside the apply locks, immediately before `TryApplyChanges`, and a moved file is requeued instead of overwritten. The window shrinks to the synchronous apply itself; Roslyn has no public way to absorb without writing. `TerseServerFixture` now fails its collection cleanup when `fixtures/FixtureSolution` holds a `git status` entry the collection did not start with, naming each path. Pinned by `SyncAsync_WhenTheFileMovesBetweenTheAbsorbAndTheApply_KeepsTheNewerTextAndAbsorbsItNext` (observed red with the watcher's predicate reverted), `AdoptAsync_WhenTheFileMovedOnBeforeTheApply_NeverWritesTheOlderText` and `AdoptAsync_WhenTheFileIsStillCurrent_AdoptsTheAbsorbedText`.
- **`replace_symbol` on a TYPE names the members its declaration drops (I651).** A positional record sent as `record Foo(int A);` over a record with a body - a complete declaration, not a header - replaced the body silently, and only the compile gate's `CS1061` rollback showed it. The replace, its `dryRun` and its rollback now carry `WARNING this replace drops N member(s) the type declared: Foo.With(int), ... - a header alone, with no body and no ';', re-heads the type and keeps every member`; a rollback also carries any `attributes dropped` warning it used to lose. A member whose signature changed is not reported as dropped. Pinned by `ReplaceSymbol_OnAPositionalRecordSentWithoutItsBody_NamesTheMembersItDrops`, `ReplaceSymbol_RolledBackBecauseItDroppedMembers_NamesThemInTheRejection`, `ReplaceSymbol_OnAPositionalRecordSentAsAHeaderAlone_KeepsTheBodyAndWarnsNothing` and `Replaced_ANestedPositionalRecordSentEndingInASemicolon_NamesEveryBodyMemberItDrops`.
- **`add_member` re-indents a multi-line declaration as one block before splicing it (I652).** A declaration written at column 0 - the way `get_symbol_source` prints one - was parsed as sent, and the formatter re-indented only its statements, so a nested collection initializer's entries landed level with their `{` and its `},` four columns left of it. Both `typeSymbolId=` and `typeSymbolIds=` now shift the block to the column the type's members sit at, as `replace_symbol` already did; the batch path used the type's own column, which is 0 under a file-scoped namespace. Pinned by `AddMember_WithANestedMultiLineInitializer_KeepsItsLayoutRelativeToTheMember` and `AddMember_WithTypeSymbolIdsAndANestedMultiLineInitializer_KeepsItsLayoutRelativeToTheMember`.
- **`write_text` no longer prescribes a no-op retry when MSBuild's build host drops a write that already landed (I666).** The write path catches the build-host RPC failure itself and compares each target's disk text with the requested content, ignoring only the line ending the write adopted. When every target holds it the answer is `ERROR Transient: <Type>: <message>  landed=<paths>  retry would be a no-op`, with a remedy naming `analyze path=<path>` (or `analyze paths=[...]`) for the diagnostics the dropped call could not report; a `files=` batch that landed only partly names `not landed=<paths>` and says to retry only those. When nothing landed, and on a `dryRun`, the answer is the unchanged `ERROR Transient` retry, so a mismatched byte only ever falls back to the old remedy. Pinned by `GuardedAsync_AWriteTheBuildHostDroppedAfterItLanded_AnswersLandedAndSteersToAnalyzeInsteadOfARetry`, `GuardedAsync_ABatchTheBuildHostDroppedHalfway_NamesWhatLandedAndWhatToRetry` and `GuardedAsync_AWriteTheBuildHostDroppedBeforeItLanded_RethrowsSoTheBoundaryStillPrescribesTheRetry`.
- **A pipe-fed `grep`/`rg` with several `-e`/`--regexp` patterns is a stdin reader (I664).** `gh run view 1 --log-failed | grep -e "error CS" -e "OrderService.cs failed"` was denied as C#/.NET source: the second pattern was taken as a file operand. Each `-e` argument is now skipped, and a positional after an `-e` still counts as a file, so `grep -e x Program.cs` stays denied. The row's own `grep -A 25 "…\[FAIL\]" | cut -c 60- | head -40` was already allowed since I638 and is pinned. Pinned by `Inspect_ForAPipeFedPatternThatNamesDotNetSource_AllowsItBecauseItReadsStdin` and `Inspect_ForATextToolThatReachesDotNetSourceBesideAPipe_StillDeniesIt`.
- **The guard expands a variable assigned earlier in the same command (I665).** `S="<scratchpad>"; wc -l "$S/release-fail.log"` was denied as C#/.NET source because `$S/…` was resolved against the cwd. A plain `NAME=value` statement at the start or after `;`, `&&` or a newline, with no `$`, backtick or nested quote in the value, is substituted into later `$NAME`/`${NAME}` references before the out-of-tree test - for judging only, never for a rewrite. Single-quoted references, a value carrying a space or a shell separator, prefix assignments (`S=x cat $S`), assignments behind `||` or a pipe, and commands with a heredoc are never expanded, and an expansion that changes the command's stage count is judged as introducing source; an unassigned `$VAR` still counts as inside the tree. **Behaviour change:** `F=src/App/OrderService.cs; cat "$F"` was allowed and is now denied, as a whole-command block with no rewrite - only when the expansion introduces a .NET source operand; a variable holding any other path keeps the verdict the unexpanded command had. On Windows a Git-Bash `/tmp/...` value is still judged inside the tree (a pre-existing limit, I676), so the expansion helps a native `C:/...` scratch path there. Pinned by `Inspect_ForAVariableAssignedAPathOutsideTheTreeEarlierInTheCommand_AllowsTheReadThatUsesIt`, `Inspect_ForAVariableThatDoesNotSoundlyExpandOutsideTheTree_StillDeniesTheRead` and `Inspect_ForAVariableAssignedADotNetSourcePath_DeniesTheReadThatUsesItWithoutARewrite`.
- `get_symbol_source` (and every `symbolId` tool) resolves a constructor's metadata name: `Type..ctor` and `Type..cctor` answered `SymbolNotFound`/`AmbiguousSymbol ... matches more than 100 symbols`, because the name was split at the dot inside `.ctor`. They now resolve exactly as `Type.#ctor` does. A **primary constructor** now answers its type's header through the parameter and base list, at the header's own line range, instead of the whole type: `BuildTools.#ctor` returned lines 9-758 and now returns line 9. Pinned by `Parse_ForAMetadataConstructorName_SplitsBeforeTheConstructorsOwnDot`, `GetSymbolSource_WithAMetadataConstructorName_ReturnsTheConstructorTheHashFormReturns` and `GetSymbolSource_OnAPrimaryConstructor_ReturnsTheTypeHeaderThroughItsParameterList`. (I657)
- **`terse uninstall` now removes the guard it installed (I660).** It used to delete only the `mcpServers` entry, leaving the `PreToolUse` guard and the `PostToolBatch` hook in Claude Code's `settings.json` calling a binary that was gone, on every tool call. When claude-code is uninstalled, every hook whose command is `terse guard…` is removed from every event; a matcher left with no hooks is dropped, and so is an event left empty. Every other hook, including a user hook sharing a matcher with the guard, is kept. The command prints `removed guard from <path>`, or `skipped guard (not a JSON object: <path>)` for a settings file it cannot parse, which it leaves untouched; a hook whose `command` is not a string no longer throws while the guard is detected. Pinned by `Unregister_RemovesEveryTerseGuardHook_AndKeepsEveryOtherHookIntact`, `Unregister_WhenAnotherHookHasANonStringCommand_KeepsItAndStillRemovesTheGuard` and `Unregister_ForAnotherClient_LeavesTheGuardInstalled`.
- **`analyze ids=TERSE1xx` no longer answers `NOT_ENABLED` beside the records it just returned (I658).** Policy findings are not analyzer descriptors, so `ids=TERSE107` printed 1 289 `TERSE107` records and `NOT_ENABLED TERSE107` in one answer. An id the active `.terse.json` policy enforces now counts as enabled, the way compiler ids and `TERSE001` already did; a rule set to `off` is still `NOT_ENABLED`. Pinned by `Unsupported_ForAnIdTheActivePolicyEnforces_DoesNotCallItNotEnabled`, `EnforcedIds_ForARuleSetToOff_LeavesOnlyThatIdOut` and `Analyze_WithAnIdTheProjectPolicyEnforces_DoesNotCallItNotEnabled`.
- A steer (`N <tool> calls in a row - …`) or an identical-call note (`repeat #N of this exact <tool> call …`) now starts on its own line. Both are sent as extra content blocks, and a client that concatenates blocks with no separator glued them onto the payload's last line, so `changedLines=41` read as `changedLines=412`. Every trailing note is now merged into the payload's last text block after one line break, so a client that concatenates blocks and one that joins them with a newline both see it on its own line; `NoServerSource_AppendsAContentBlockExceptThroughTrailingNote` fails on any other appender. Pinned by `ASteerAppendedAfterAPayload_StartsOnItsOwnLineWhenTheClientConcatenatesTheBlocks`. (I647)
- The repeat steer no longer claims two calls are "ONE call" when they differ in `dryRun`, `workspace`, `allowErrors` or `verbose`, because one plural call carries only one value of each. A planner subagent's `replace_symbol dryRun=true` made the main thread's next real `replace_symbol` answer `2 replace_symbol calls in a row - these are ONE call: symbolIds=[…]`, naming an id the main thread never sent. The run is still process-wide: over stdio all agents share one MCP session and the request carries no per-agent identity, so two agents sending same-shaped calls still share a run. Pinned by `TwoCallsThatDifferInACallWideArgument_DrawNoSteerClaimingTheyAreOneCall` and `Steer_ForASecondCallWhoseDryRunDiffersFromTheFirst_SaysNothingBecauseOneCallCannotCarryBoth`. (I648)
- **The shipped-skill token budget no longer counts carriage returns.** On a CRLF checkout `TheShippedSkill_StaysWithinItsTokenBudget` counted every `\r`: 27 216 measured on Windows against a 27 200 budget that ubuntu CI's LF checkout passed. It now measures LF-normalized text, as CI does. The raw `tokens=N` line of `read_text` is unchanged. (I662)

- **`get_file_outline` and `get_type_outline` `contains=` now match fields and constants.** A field declaration has no declared symbol of its own (it lives on each variable declarator), so the filter skipped every field and answered `1 of 47 members` for `contains="Pressure"` on a type declaring `PressureBytes` and `PressureFloor` - a false-empty answer the names-only view contradicted. Each matching declarator is now listed on its own line; the `N of M members` count is unchanged in meaning. Unfiltered outlines are unchanged and still list no fields. Pinned by `GetFileOutline_WithContainsNamingAField_ListsTheFieldAndCountsIt`, `GetFileOutline_WithContainsNamingAConstant_ListsTheConstant`, `GetTypeOutline_WithContainsNamingAField_ListsTheField` and `GetFileOutline_WithoutContains_KeepsItsFormatAndListsNoField`. (I656)

### Changed

- `edit_text row=` first picks the table row whose first cell LEADS with the identifier - its first whitespace-delimited token, with `**` and backticks stripped - and falls back to the substring match only when no row leads with it. `row="I609"` now moves the `**I609**` row even when another row's first cell cites I609, instead of answering `matches the first cell of 2 table rows`. Two rows leading with the same identifier, or several rows that merely contain it, are still refused with the candidate lines. Pinned by `Matching_WhenOneRowLeadsWithTheIdentifierAndAnotherCitesIt_PicksTheRowItLeads` and `EditText_WithARowIdentifierThatLeadsOneFirstCellAndIsCitedInAnother_MovesTheRowItLeads`. (I649)

## [0.69.1] - 2026-09-26

The `v0.69.0` tag was pushed but never published: its release run went red on one E2E test before the
pack step, so nothing reached nuget.org or the GitHub releases page. 0.69.1 ships exactly the 0.69.0 tool
surface below, plus two test fixes. No tool, parameter, default or response format changed.

### Fixed

- `RunTests_RepeatedAfterAnExternalEditTheWatcherHasNotDrained_RunsAgainInsteadOfReplayingStale` no longer inherits
  the run stamp from the tests before it. On the release runner a late watcher event from a neighbour moved
  the stamp between its two priming calls, so the second one re-ran instead of replaying. The primer now repeats
  the identical call, up to five times, until it replays; the post-edit assertion is unchanged, and
  `RunTests_RepeatedWithNothingWrittenInBetween_AnswersUnchangedInsteadOfRunningAgain` still pins that the
  second identical call replays on a quiet server.
- `AnEditIntroducingAnInfoDiagnostic_CountsItInsteadOfAnsweringAsIfTheTierDidNotExist` restores the file before
  retrying after `ERROR Transient`. A dropped build-host call had already landed the write on a windows runner,
  so the identical retry answered `0 files changed` and could not report the diagnostic it introduced.

## [0.69.0] - 2026-09-26

> **Response-format change (MAJOR under this project's rules; on 0.x the MINOR segment carries it).**
> `gate` over its changed-file default and `analyze changed=true` now apply `baseRef=HEAD` on a git
> tree when no `baseRef=` is passed (`baseRef=""` restores every finding), and a narrowed `gate`
> verdict ends `preExisting=N`. A `write_text` that replaces a file with content opens its one-line
> success with `overwrote existing  `, and one keeping under a quarter of that file's content lines is
> refused unless the new `overwrite=true` is passed. An applied edit carrying only `.terse.json` policy
> warnings answers in the condensed form. A `build`/`run_tests` whose output is locked only by another
> process answers `the workspace was NOT unloaded` instead of unloading and retrying. `move_type_to_namespace`
> on a nested type lifts it instead of renaming the file's namespace. New parameters: `run_tests
> detach`/`status`, `gate paths`, `delete_symbol symbolIds`, `write_text overwrite`, `read_text lines`,
> `search_text`/`search_regex paths`; `find_files globs=` now answers beside `root=`.

### Added

- **`run_tests detach=true` answers `run_tests DETACHED id=<id>` at once and runs in the background; `run_tests status="<id>"` answers `run_tests RUNNING id=<id> <n>s` or the finished verdict (I632).** A run past the client's 120 s foreground limit no longer blocks a call or costs a `TaskOutput` poll turn. The detached run holds the solution exactly as a foreground one does, so a second `build`/`run_tests` still answers `RunInFlight`, and a green detached run feeds the `UNCHANGED` memo. Ids live for the process; the 16 newest runs are kept. Covered by `RunTests_Detached_AnswersAnIdAtOnce_AndStatusReturnsTheFinishedVerdict`, `RunTests_StatusOfADetachedRunStillBuilding_AnswersRunningAndItsAge`, `RunTests_StatusOfAnUnknownId_IsRefusedWithARemedy`, `Status_WhilePending_AnswersRunning_AndOnceFinished_AnswersTheVerdict`, `Status_ForARunThatThrew_AnswersTheRenderedErrorRatherThanRunningForever` and `Status_ForAnIdNeverIssued_IsRefusedNamingItWithARemedy`.
- **`gate` takes `paths=`, and the parameter spellings agents carry over from a sibling tool or from `Grep` bind instead of being refused (I644).** A one-week scan counted 20 `InvalidArgument ... unrecognized` refusals, each a re-issued call: `gate paths` 4, `get_type_outline typeName` 4, `load_workspace name` 3, `add_member code` 2, `replace_symbol content` 2, `list_projects contains` 2 and `search_text output_mode`/`-A`/`-C` 2. `gate paths=[...]` gates several files, directories or globs as ONE verdict over their union and refuses by name an entry that matches no document. The rest bind before the unrecognized-parameter check - on the stdio server and in `terse call` alike, at zero schema tokens: `typeName` -> `symbol`, `name` -> `path`, `code`/`content` -> `declaration` (`add_member`, `replace_symbol`), `contains` -> `filter`, and on `search_text`/`search_regex` `-A`/`-B`/`-C` -> `context` and `output_mode=count|files_with_matches|content` -> `countOnly=true|true|false`. An alias passed beside its canonical parameter, an `output_mode` nothing maps and every other unknown name are still refused. `replace_symbol path=` stays refused: that tool resolves no name inside a file. Covered by `Gate_OverSeveralPaths_AnswersOneVerdictOverTheirUnion`, `Gate_WithAPathsEntryMatchingNoDocument_IsRefusedNamingThatEntry`, `ObservedSiblingSpellings_BindToTheirCanonicalParameter_InsteadOfAnsweringInvalidArgument`, `AnAliasBesideItsCanonicalParameter_IsStillRefusedByName`, `Call_WithAnObservedSiblingSpelling_BindsItExactlyAsTheServerWould` and `EveryAlias_NamesAParameterItsToolDeclares_AndIsNotItselfDeclared`.
- **`move_type_to_namespace` on a NESTED type lifts it out of its container to namespace level in the same file (I634)**, instead of renaming the whole file's namespace (which moved the container and left the type nested). It lands `internal` - `public` only when it and its container are both public - and every `Outer.Nested` reference becomes `Nested`, in one compile-gated edit where it used to cost `delete_symbol force allowErrors` + `add_member path=` and a transiently broken tree; the lifted text is dedented by its own column, never reflowed. `targetNamespace` may be omitted or be the file's own namespace; another namespace, a type nested two deep, a generic container, a partial nested type and a name the namespace already declares are refused with a remedy. Covered by `MoveTypeToNamespace_ForANestedPrivateRecord_LiftsItToNamespaceLevelAsInternalAndUnqualifiesItsReferences`, `MoveTypeToNamespace_ForANestedPublicClassOfAPublicType_KeepsItPublic` and `MoveTypeToNamespace_ForANestedTypeAndAnotherNamespace_RefusesAndNamesTheFileNamespace`.
- **`search_text` and `search_regex` take `paths=` (I615)** - up to 10 globs searched as ONE file set, OR-ed by compiled matcher, in the workspace or under `root=`, combining with `glob=` which is taken first. `paths=` is the batch spelling `analyze`, `cleanup`, `format`, `read_text` and `get_file_outline` already take, and it was refused here. Wrapping the globs as one `{g1,g2}` brace glob was refuted: a bare `*.md` would stop matching below the root. Covered by `SearchRegex_WithPaths_SearchesTheUnionOfEveryGlobInOnePass`, `SearchText_WithPathsAndRoot_SearchesTheUnionOfThoseGlobsUnderThatDirectory` and `SearchText_WithABlankPathsEntry_RefusesItByName`.
- **`read_text lines="40-200"` (or `"42"`) (I609)** reads one range as one value, the same read as `startLine=`/`endLine=`, and is refused by name beside them, `tail=` or `ranges=`. To pay for the parameter inside the 1024-token schema cap, the `read_text` description drops its clause about what a verbose whole-file read costs; that behaviour is unchanged. Covered by `ReadText_WithLinesAsOneRange_ReadsExactlyWhatStartLineAndEndLineRead`, `ReadText_WithLinesNamingOneLine_ReadsThatLineOnly`, `ReadText_WithLinesBesideAnotherRangeForm_RefusesNamingLines`, `ReadText_WithLinesBesideRanges_RefusesNamingLines` and `ReadText_WithAMalformedLinesValue_RefusesItByName`.
- **`delete_symbol symbolIds=[...]` deletes several members as ONE compile-gated edit (I608).** Up to 20 ids, across files; a reference that sits inside another member of the same batch no longer counts as a usage, so extracting helpers into a new file and deleting the originals is one call instead of a whole-type `replace_symbol` (~1 900 tokens) or one `delete_symbol` per member. `symbolId=` beside `symbolIds=` is refused, and an id declared in a `.razor` file is refused with a steer to the single `symbolId=` delete, which edits the Razor source. Covered also by `DeleteSymbol_WithSymbolIdsNamingARazorMember_IsRefusedWithTheSingleDeleteRemedy`. Covered by `DeleteSymbol_WithSymbolIds_RemovesEveryMemberAsOneEdit` and `DeleteSymbol_WithSymbolIdsOneOfWhichIsStillReferenced_IsRefusedAndNamesIt`.
- **`terse install --guard` also registers a Claude Code `PostToolBatch` hook** (`terse guard --post-batch`, I643). When a batch held exactly one read-only terse-sharp call, it injects one sentence after the tool results asking the next response to request every independent call at once; any other batch, a writer, a build, or a payload shape it does not recognise injects nothing. An install from an earlier version reads `guard=stale` and is rewritten on the next server start. `terse uninstall` still removes neither hook. Covered by `Decide_ForABatchOfOneTerseReadCall_InjectsTheBatchingNudge`, `Decide_ForAnythingButOneTerseReadCall_InjectsNothing`, `EveryNudgedTool_IsADeclaredTerseTool`, `RunAsync_ForABatchItDoesNotRecognise_WritesNothing`, `InstallGuard_RegistersThePostToolBatchNudgeBesideThePreToolUseGuard_AndKeepsEveryOtherHook` and `AssetsAsync_ForAGuardInstalledBeforeThePostToolBatchHook_ReportsItStale`.

### Changed

- **Response format (I612):** an applied edit whose only extra lines are `.terse.json` policy findings (`WARNING policy  …` or `WARNING policy overridden  …`) now answers in the condensed form - those lines plus one `<path>  changedLines=N` per file - instead of the whole unified diff. `verbose=true` restores the diff; a policy-file notice (unreadable `.terse.json`, unknown rule key) and a `dryRun` still print in full. Measured: `add_member` over 5 files with 19 `TERSE107` warnings answered ~5 500 tokens of diff. Covered by `ApplyAsync_WithActionWarn_AnswersTheWarningAndOneLinePerFileInsteadOfTheDiff`, `ApplyAsync_ForAViolationWithAllowPolicy_AnswersTheOverrideAndOneLinePerFileInsteadOfTheDiff`, `ApplyAsync_WithActionWarnAndVerbose_StillReturnsTheDiff` and `ApplyAsync_WithAMalformedTerseJson_KeepsTheFullResponse`.
- **`write_text` refuses to replace an unrelated file, and says when it overwrote one (I595).** Two files that already existed - a 45-member fixture referenced by four tests, and a 4-test class - were silently replaced in one session by an agent that believed it was creating them; the first cost a 50-failure, 10-minute suite run and 8 repair calls. A single `path=` write now counts how many of the existing file's content lines (trimmed, carrying a letter or digit) survive in the new content and refuses it when fewer than a quarter do, naming the new `overwrite=true` in the remedy; `force=true` does not lift it, a `ref=` restore never needs it, and a `files=[...]` entry is refused the same way (section and row moves stay exempt). A quiet success that replaced a file with content now opens `overwrote existing  <name>  changedLines=N`. The row's literal "shares no line" rule was rejected: every C# file shares its `namespace` line, so it would have missed both incidents. Covered by `WriteText_OverAnExistingFileItKeepsAlmostNothingOf_IsRefusedUnlessOverwriteIsPassed`, `WriteText_ReplacingAnExistingFile_SaysSoInItsOneLineAndCreatingOneDoesNot`, `WriteText_ForcingACSharpFileOverAnUnrelatedOne_IsStillRefusedWithoutOverwrite`, `WriteText_AFilesBatchOverAnUnrelatedExistingFile_IsRefusedUnlessOverwriteIsPassed`, `Measure_RefusesOnlyAWriteThatKeepsUnderAQuarterOfTheContentLines`, `Measure_CountsOnlyLinesCarryingALetterOrDigit` and `Marked_PrefixesOnlyAQuietWriteThatChangedAFileWithContent`; `WriteText_WithRef_RestoresTheFileFromThatRevision` now passes `overwrite=true` for its deliberate damage write.
- **`replace_symbol addTo=` names any type in the workspace, not only the targets' own containers (I614, closes I630).** A batch whose replaced members and new members live in different types - helpers for a type the batch does not replace, or an interface member beside the implementations that satisfy it - was refused with `addTo=X names none of the containing types of these targets`, costing a separate `add_member` plus a `retryWith` replay. A container no target lives in is now resolved as `add_member`'s `typeSymbolId` is and its members join the same compile-gated edit, so a set of declarations that only compiles together is ONE call; a name that resolves to no type answers `addTo=X names no type add= can land in: ...`. Covered by `ReplaceSymbol_AddToNamingATypeNoTargetLivesIn_LandsTheInterfaceMemberBesideItsImplementationsAsOneEdit` and `ReplaceSymbol_AddToNamingNoTypeInTheWorkspace_IsRefusedNamingTheContainer`.
- **A multi-file `usings=` lands each entry only in the files that need it (I611).** `add_member typeSymbolIds=` and `replace_symbol symbolIds=` spanning two or more files keep an entry in a file only when removing it there would add a compile error, and drop it from the others; an entry no file needs still lands everywhere, and a single-file edit is unchanged. Covered by `AddMember_WithTypeSymbolIdsAndUsings_LandsEachUsingOnlyInTheFilesThatNeedIt` and `AddMember_WithTypeSymbolIdsAndAUsingNoFileNeeds_StillLandsItInEveryFile`.
- **`gate` over the changed files defaults to `baseRef=HEAD` and counts what it folds (I613).** A `gate` with no `baseRef=` over 13 changed files returned 90.7 KB, because it listed 369 findings that already existed on those files. On a git tree, the changed-file default now keeps only the findings on lines the working tree changed against HEAD and ends the verdict `preExisting=N`; `baseRef=""` opts back into every finding, `path=`, `paths=` and `solution=true` are unchanged, and a tree git does not track answers as before. Covered by `Gate_OverTheChangedFilesWithNoBaseRef_FoldsWhatTheWorkingTreeDidNotChange_AndBaseRefEmptyOptsOut`.
- **`analyze changed=true` defaults to `baseRef=HEAD`, so the end-of-task sweep reports what the task changed (I607).** `analyze changed=true severity=info` returned 174 records, 172 of them policy findings on members the task never touched, against 2 actionable `CS8019`. With no `baseRef=`, `changed=true` now narrows to the lines the working tree changed against HEAD on a git tree and folds the rest into the existing `N pre-existing finding(s) ... against HEAD` note; `baseRef=""` lists them again. Covered by `Analyze_WithChangedAndNoBaseRef_FoldsWhatTheWorkingTreeDidNotChange_AndBaseRefEmptyOptsOut`.
- **`find_implementations` and `get_symbol usages=true` skip the second whole-solution scan (`FindOverridesAsync`) for a member nothing can override (I605)** - not `virtual`, `abstract` or `override`, `sealed`, or declared in a sealed type or a struct - which is most members; `FindImplementationsAsync` still runs for every member, so interface implementations are unaffected and every answer is unchanged. Covered by `CanBeOverridden_IsTrueOnlyForAMemberSomethingCouldStillOverride`, `FindImplementations_ForANonVirtualMember_AnswersZeroWithTheReason` and the unchanged `FindImplementations_ForAnAbstractMember_NamesTheOverride`.
- **A locked output no longer unloads the workspace when unloading cannot release the lock (I610).** When MSBuild names at least one holder and every named holder is alive, is not this server and is not named `dotnet`, `*BuildHost*` or `*MSBuild*`, `build`/`run_tests` answer `NOTE the output is locked only by processes that are neither this terse server ... the workspace was NOT unloaded and the <operation> was not retried` plus the holder list - no unload, no reload, no second run, and the realized compilations stay warm. A holder that may be this server's own, a gone pid, or no named holder keeps the unload-and-retry. The answer-from-a-pre-build-snapshot half of the row was not built. Covered by `UnloadCannotRelease_WhenEveryNamedHolderIsAnotherLiveProcess_IsTrue`, `UnloadCannotRelease_WhenAHolderMayBeThisServerOrIsGoneOrNoneIsNamed_IsFalse`, `RunTests_WhenTheOutputIsLockedByAnotherProcess_WarnsAndKeepsTheWorkspaceLoadedInsteadOfUnloadingIt` and `ALockedOutput_HeldByAnotherProcess_WithASecondWorkspaceLoaded_LeavesBothLoadedAndRetriesNothing`, which replace the two tests that asserted the retry for a lock held by the test process.
- **Memory pressure is judged against the machine, not a constant** (I631). A non-MRU workspace idle for a minute gives its compilations back once the managed heap passes 60 % of `GC.GetGCMemoryInfo().TotalAvailableMemoryBytes`, never below the previous 2 GB, so a 64 GB box no longer drops warm workspaces at 2 GB. Covered by `Pressure_ScalesToSixtyPercentOfAvailableMemory_WithTwoGigabytesAsTheFloor` and `PressureBytes_OnThisMachine_IsSixtyPercentOfWhatTheGcMayUse`.

### Fixed

- **A piped `grep`/`head` whose pattern names a `.cs` file is a stdin reader again** (I638). `gh run view 1 --log-failed 2>&1 | grep -E "error CS|Failed ToolGuardTests.cs" | head -60` was denied as C#/.NET source because the pattern text was scanned like an operand - `2>&1` and `-E` were not the trigger. A text command fed by a pipe that names no operand, no redirect, no substitution and no recursive or `-f` flag now runs; the same command unpiped, or with a file operand, is still denied, and so are a piped `sed`/`awk` (their script can read a file) and `grep -d recurse`. Covered by `Inspect_ForAPipeFedPatternThatNamesDotNetSource_AllowsItBecauseItReadsStdin` and `Inspect_ForATextToolThatReachesDotNetSourceBesideAPipe_StillDeniesIt`; `Inspect_ForATextReadLaterInACompoundCommand_Denies` now pipes into `grep x Foo.cs`, a real file operand, since a bare pattern no longer counts as one.
- **The guard's out-of-tree carve-out expands `~`, `~/`, `$HOME` and `${HOME}`** (I639). `wc -c ~/notes/hooks.md` and `find ~/.claude/projects -name '*.jsonl'` were denied as C#/.NET source - naming `search_text`, which cannot read a file outside the workspace - while the absolute spelling of the same path was allowed. A home-relative path outside the tree is now judged like its absolute spelling; `~user/`, `$HOMEDIR` and a relative path still count as inside. Covered by `Inspect_ForAHomeRelativePathOutsideTheTree_AllowsItLikeItsAbsoluteSpelling` and `Inspect_ForAPathThatDoesNotExpandToTheUserProfile_StillCountsItAsInsideTheTree`.
- **`replace_symbol` keeps a target's own parameter-list layout when the sent list differs only in whitespace (I633).** A declaration re-typed with its parameters at a different indentation - the same tokens and comments - no longer rewrites the untouched parameter lines; a multi-symbol replace measured 5 collateral hunks, +20 -20 lines of pure whitespace. Any token or comment change still lands as sent. Covered by `ReplaceSymbol_WhoseParameterListDiffersOnlyInLayout_KeepsTheTargetsOwnLayout` and `ReplaceSymbol_WhoseParameterListChangesMoreThanLayout_LandsTheSentList`.
- **`analyze ids=` reads a JSON-array spelling instead of declaring its ids `NOT_ENABLED` (I606).** `ids=["CS8019", "TERSE001"]` answered `NOT_ENABLED ["CS8019", "TERSE001"]` and 0 records, because the ids were split on commas and trimmed of whitespace only, so the brackets and quotes stayed inside each id and matched no diagnostic - the row's descriptor-only diagnosis was wrong, compiler and `TERSE001` ids have been exempt since 0.37.0. Each entry is now trimmed of `[`, `]`, `"` and `'`; `cleanup ids=` shares the parser. Covered by `Analyze_WithIdsWrittenAsAJsonArray_ReadsTheIdsInsteadOfDeclaringThemNotEnabled`.
- **`gate baseRef=` writes only the files the working tree changed against that ref (I635).** `baseRef=` narrowed the findings `gate` reported but not the files its format and cleanup steps wrote, so `gate baseRef=HEAD path="src/**/*.cs"` reformatted six files outside the change set, each costing a restore call. Both write steps now take the same file set the findings are narrowed to, and a scope with no changed file answers `0 files changed - no document in scope differs from the baseRef` instead of writing. Covered by `Gate_WithBaseRefOverAGlob_WritesOnlyTheFilesTheWorkingTreeChanged`.
- **`read_text` reads a file another process holds open for writing (I640).** It read through `File.ReadAllTextAsync`, which opens `FileShare.Read`, so a live test log, build output or transcript answered `ERROR InvalidArgument: IOException` - 17 refusals and 11 shell fallbacks in one week. It now opens `FileShare.ReadWrite | FileShare.Delete`, as `search_text` already did; a handle that shares no read access answers the new `ERROR FileLocked`, whose remedy names `find_files stamps=true` rather than `tail=`, which opens the file the same way. Covered by `ReadText_OnAFileAnotherProcessHoldsOpenForWriting_ReadsItInsteadOfRefusing` and `ReadText_OnAFileHeldWithNoReadSharing_AnswersFileLockedInsteadOfAnArgumentError`.
- **`find_files globs=` answers beside `root=` (I641).** A batch over an outside directory was refused - 22 refusals and 15 retries in one week - although `root=` already answered one glob. The batch now walks that directory once and answers every glob under its own header, tagged `outside-workspace`. Covered by `FindFiles_WithGlobsAndRoot_AnswersEveryGlobUnderItsOwnHeaderOverThatDirectory` and `FindFiles_WithGlobsAndARelativeRoot_RefusesTheRootOnceForTheWholeBatch`, which replace the refusal test.
- **A run of `write_text delete=true` or `ref=` calls no longer draws the `files=[...]` steer (I616).** A `files=` entry carries only `path`, `content` and `force`, so three `obj/` deletes and six `ref=HEAD` restores were each told to batch into a shape that cannot express them. `delete`, `recursive` and `ref` now reset the run the way `startLine`/`endLine`/`tail`/`section` do on `read_text`; a `false` or `null` value does not. Covered by `ARunOfWriteTextDeletesOrRestores_DrawsNoFilesSteerItCannotExpress` and `Unbatchable_ForAWriteTheFilesEntriesCannotExpress_SuppressesTheRunSteer`.
- **`move_type_to_namespace` wrote `namespace X ;`** on a file-scoped namespace, because the new name took a hard-coded trailing space; it now keeps the old name's own trivia. Covered by `MoveTypeToNamespace_RenamingANamespace_WritesNoSpaceBeforeTheNewName`.
- **I598** `write_text` on a NEW `.cs` file: the description, `SKILL.md` and `CLAUDE.md` said every new error is rolled back, but a `CS0246`/`CS0234` that a new file cannot resolve lands and is reported `UNRESOLVED` (by design since **I79**). The description now says so, and a `dryRun` of such an edit says `the edit would be applied, not rolled back` instead of claiming `the edit was applied`. Covered by `WriteText_ADryRunOfANewFileWithAnUnresolvedName_SaysTheEditWouldLandAndWritesNothing`, `WriteText_ANewFileWhoseOnlyErrorIsAnUnresolvedName_LandsAndSaysItWasNotRolledBack`, `WriteText_ANewFileWithAnErrorThatIsNotAnUnresolvedName_IsRolledBackAndNeverWritten` and `WriteText_Description_SaysANewFileWithAnUnresolvedNameLandsInsteadOfRollingBack`.

## [0.68.0] - 2026-09-23

> **Response-format change (MAJOR under this project's rules; on 0.x the MINOR segment carries it).**
> A `run_tests` verdict for a `test=`, `tests=` or `filter=` run with no `project=` may end with one
> new `NOTE the filter matched tests in N of M test projects ...` line, and `replace_symbol` refuses
> `fix=` beside a replacing `declaration=`/`declarations=`. `replace_symbol` on a
> type now accepts the type's header alone. Every change answers a field report against 0.67.0 on a
> 148-project WPF solution. The second round of those reports changes four more shapes: an applied
> edit's condensed counters lead with the delta - `errors=+0 (58828 in scope)` instead of
> `errors=58828 (+0)` (the `dryRun`/`verbose` form is unchanged); `get_diagnostics` may add an
> `occurrences=N errors=N warnings=N` line and takes `baseRef=`; a `compilations=realized` note
> after an idle drop says `again - drop #N ...` instead of `once per load`; and `search_text`,
> `search_regex` and `find_files` read a `path=`/`glob=` naming a directory as everything under it.

### Fixed

- **A corrected payload passed beside `retryWith=` is applied instead of the held one.**
  `replace_symbol`, `replace_symbol_body` and `add_member` preferred the held declaration over a
  `declaration=`/`declarations=`/`body=` passed with the token, and `write_text` ignored `content=`
  beside `retryWith=` entirely, so a corrected retry failed with the identical `CompileRegression`
  and only a full re-send without the token landed - three lost calls in the report. The passed text
  now outranks the held one, as `symbolId=` already did; the held `add=`, `addTo=` and `usings=`
  still ride along - on a held batch too, where `declarations=` beside the token used to be ignored.
  `fix=` beside a replacing declaration is refused naming both, rather than one being dropped. The
  `write_text` retry note now names `force=true`, which a `.cs` replay still needs. Closes `I596`. Covered by
  `CompileGateE2ETests.ARetryCarryingACorrectedPayload_AppliesThatPayloadInsteadOfReplayingTheHeldOne`
  and `FileToolsE2ETests.WriteText_RetriedWithACorrectedContent_WritesThatContentInsteadOfReplayingTheHeldOne`,
  both observed failing before the fix.
- **`get_file_outline contains=` and name resolution reach constructors.** `contains="#ctor"` and
  `contains="TypeName("` answered `0 of 77 members`, `get_symbol_source symbolId="Type.#ctor"`
  answered `declares no such member`, and that refusal's nearest list left constructors out, so a
  30-parameter constructor id was reachable only through `get_type_outline ids=full`. A
  constructor now matches `contains=` on `ctor` or its type's name, `Type.#ctor` (and `#cctor`)
  resolves with or without `path=`, and the nearest list names constructors by id. Covered by
  `NavigationToolsE2ETests.GetFileOutline_WithContainsNamingTheConstructor_ListsTheConstructor`,
  `NavigationToolsE2ETests.GetSymbolSource_WithPathAndAConstructorName_ReturnsTheConstructor` and
  `NavigationToolsE2ETests.GetSymbolSource_OnAMemberTheTypeDoesNotDeclare_OffersItsConstructorAmongTheNearest`.
- **A directory passed as `search_text path=` is searched, not silently missed.** It was compiled as
  a glob matching one file of that name and answered `0 matches`; a `path=`/`glob=` with no wildcard
  naming a directory now means everything under it, in `search_text`, `search_regex` and
  `find_files`. Covered by `NavigationToolsE2ETests.SearchText_WithADirectoryAsItsPath_SearchesEveryFileUnderIt`.
- **`skipped N files over 16 MB` names the first one**, so a zero that may hide in it can be judged.
  Covered by `NavigationToolsE2ETests.SearchText_OverAFileTooLargeToScan_NamesTheFileItSkipped`.
- **`get_diagnostics` reconciles its count with an edit's `errors=`.** An edit reported `errors=12`
  and the next `get_diagnostics` listed 3 lines, because a line folds every position of one id and
  message. When it folded any, the answer now adds `occurrences=12 errors=12 warnings=0`. Covered by
  `CompileGateE2ETests.GetDiagnostics_WhenALineFoldsSeveralPositions_CountsTheOccurrencesAnEditCounterReports`.
- **`write_text` names every declaration an overwrite of a `.cs` file drops.** A file re-sent with
  only its fields and constructor compiled, and five methods vanished with no signal. The write
  still lands, and now carries `WARNING this overwrite drops 5 declaration(s) the file declared: ...`
  - `dryRun` included. Covered by
  `FileToolsE2ETests.WriteText_OverwritingACSharpFileWithoutSomeOfItsMembers_NamesEveryDeclarationItDrops`.
- **A timed-out `run_tests` names the retry.** The 600 s default read as the ceiling; the remedy now
  says `retry with timeoutSeconds=1200, the maximum is 3600`, and at the maximum names `projects=`
  to split the run. Covered by
  `DotnetRunnerTests.RenderNoResults_ForARunStoppedAtItsDeadline_NamesTheLongerTimeoutToRetryWithAndTheCeiling`.
- **`changed_files` warns when its `path=` names nothing on disk**, and says a space does not split a
  pathspec, instead of answering a silent `0 files`. Covered by
  `GitToolsE2ETests.ChangedFiles_WithTwoPathsInOnePathspec_SaysTheZeroProvesNothingInsteadOfAnsweringASilentZero`.
- **`xaml_set_property` no longer leaves a double space** before a self-closing tag's ` />`.

### Added

- **`replace_symbol` on a type takes the header alone.** Adding one attribute to a 250-line class
  used to need the whole body re-sent, or an ungated `edit_text force=true`; a header-only
  declaration (`[Export(typeof(IFoo))]\npublic sealed class Foo : IFoo`) was refused with
  `did not parse: { expected`. A declaration of the same kind with no body now re-heads the type -
  attributes, modifiers, name, type parameters, base list and constraints - and keeps every member,
  through the same compile gate. A complete declaration still replaces the whole type, and a
  positional record ending in `;` is not a header. Covered by
  `CompileGateE2ETests.ReplaceSymbol_OnATypeWithItsHeaderAlone_ReplacesTheHeaderAndKeepsEveryMember`
  and `MemberDeclarationTests.Headed_ADeclarationThatIsNotABareHeaderOfTheSameKind_IsNotSpliced`.
- **An unscoped filtered `run_tests` names the project that matched.** `run_tests test="...Tests"`
  with no `project=` builds and searches the whole solution - 107 s in the report for a fixture that
  lives in one test project. When the results came from fewer test projects than the solution holds,
  the verdict now ends with `NOTE the filter matched tests in 1 of 3 test projects, but the whole
  solution was run - pass project="<name>" to build and run only that one` (`projects=[...]` up to
  ten); a filter that matched every test project says nothing.
  The project is taken from the run's own results, never guessed up front: `test=` is a substring
  filter, so no declaration search can prove which projects it reaches. Covered by
  `ChangedTestSelectionE2ETests.RunTests_WithAFilterAndNoProject_NamesTheOnlyProjectThatMatchedSoTheNextRunCanBeScoped`.
- **`get_diagnostics` takes `baseRef=`.** `analyze` could scope to the lines a change touched and
  `get_diagnostics` could not, so ~17 pre-existing `CS4014` errors in untouched files reappeared in
  every convergence read of a refactor. `baseRef=HEAD` keeps only the diagnostics on lines the
  working tree added or changed against that ref and folds the rest to `N pre-existing
  diagnostic(s) were not reported`; a `baseRef` call always runs. Covered by
  `CompileGateE2ETests.GetDiagnostics_WithBaseRef_FoldsTheDiagnosticsNoChangedLineCarriesIntoOneCount`.
- **`replace_symbol append=true` adopts an `add_member` rejection.** Three new fields rejected for
  `CS8618` because the constructor that assigns them is a third declaration had no transactional
  way out but a monolithic `replace_symbol` re-sending everything. `replace_symbol retryWith=<the
  add_member token> append=true symbolIds=[ctor] declarations=[...]` now lands the held members as
  `add=` entries in their own types beside the member that changes with them, in ONE compile-gated
  edit; `add=` beside it adds more, routed to the same type. The `add_member` rejection says so.
  Covered by
  `CompileGateE2ETests.AnAddMemberRollback_AdoptedByReplaceSymbolWithAppend_LandsTheHeldMemberBesideTheMemberThatNeedsChanging`.
- **`xaml_set_property`, `xaml_add_element` and `xaml_remove_element` take `@<line>` and a trailing
  path.** The addressing grammar was the full element path, sibling indexes included
  (`UserControl/Grid/Grid[1]/SplitButton/SplitButton.Items/Menu`), and `xaml_outline` never prints
  it - six guesses in the report were all refused. A target is now also `@140` (the `:140` the
  outline prints) or any trailing run of the path, whose segments match with or without their
  `[n]` index; a refusal names up to eight addressable candidates with their `@line`. Covered by
  `XamlToolsE2ETests.XamlSetProperty_AddressedByAPathSuffixUnderAPropertyElement_LandsOnTheOneElementItNames`,
  `XamlToolsE2ETests.XamlSetProperty_AddressedByTheLineTheOutlinePrinted_LandsOnThatElement`,
  `XamlToolsE2ETests.XamlSetProperty_OnAnAmbiguousSuffix_NamesEveryCandidateAsAnAddressableTarget` and
  `XamlToolsE2ETests.XamlSetProperty_OnATypeNameThatMatchesNothing_NamesTheValidTargetsOfThatFile`.

### Changed

- **Under memory pressure the most recently used workspace keeps its compilations.** The 2 GB
  pressure threshold is below what ONE 148-project workspace holds, so every idle minute - typically
  a build or test run holding no lease - dropped its compilations and the next call re-realized them
  for 50-127 s: eight times in one session, each printed as `once per load, not per call`. Pressure
  now releases only the workspaces other than the most recently used one, which still drops at its
  own `--idle-minutes`; a re-realization says `again - drop #N released them after Nm idle`. Covered
  by `WorkspaceRegistryTests.DropIdleCompilations_UnderMemoryPressure_SparesTheMostRecentlyUsedWorkspaceUntilItsOwnIdleTimeout`
  and `RealizedNoteTests.Realized_AfterAnIdleDrop_SaysItIsARealizationAgainAndWhy`.
- **An applied edit's counters lead with the delta.** `errors=58828 (+0)` made the absolute count of
  every pre-existing breakage the first thing read; the condensed form is now
  `errors=+0 (58828 in scope)`. Covered by
  `ResponseCompressionTests.Counters_ForAnEditThatAddedNothingToAlreadyBrokenCode_LeadsWithTheDeltaAndCallsTheRestInScope`.
- **The batching steer stays quiet on a call that could not have been batched.** `2 read_text calls
  in a row` fired when the second path came out of the first answer, and `2 run_tests calls in a
  row` when the second run existed because the first timed out. A call whose argument the previous
  answer names, or that follows an `ERROR` or a timeout, now starts a new run. Covered by
  `RepeatSteerTests.Steer_ForACallWhoseArgumentThePreviousAnswerNamed_SaysNothingBecauseTheTwoCouldNotHaveBeenOneCall`
  and `RepeatSteerTests.Steer_ForARetryOfACallThatTimedOut_SaysNothingBecauseTheRetryExistsOnlyBecauseTheFirstFailed`.
- **The guard denies a batch whole when only `echo` framing would survive the strip.** A chain like
  `echo '=== log' && git show --stat HEAD && echo '=== tags' && git tag --list` ran its labels and
  nothing they labelled. When every kept part is `echo`, `printf`, `true` or `:`, the batch is now
  refused whole, naming each replacement. Covered by
  `ToolGuardTests.Guard_ForABatchWhoseOnlyUnreplacedPartsAreEchoFraming_DeniesItWholeInsteadOfRunningTheLabels`.
- **`edit_text`'s description says what `force=true` does on a `.cs` file:** a plain, ungated text
  edit of any snippet, not only a declaration's attributes.

## [0.67.0] - 2026-09-21

> **Response-format changes (MAJOR under this project's rules; on 0.x the MINOR segment carries it).**
> Four responses moved: `find_implementations` now answers derived classes and overrides as well as
> interface implementations and carries a reason when it finds none, an outline keeps a parameter's
> attributes, the sentence above a `retryWith` token is written per tool, and `workspace_status` /
> `load_workspace` report `analyzers=N unresolved in M project(s)`. `replace_symbol` also gains
> `addBefore=`, `addAfter=` and `addPosition=`. Every change answers a defect reported from the field
> against 0.66.0 on a 148-project WPF solution.

### Fixed

- **An unresolved analyzer reference no longer breaks every `SymbolFinder` call.** A project whose
  `<Analyzer>` item names an assembly that is not on disk loads with a reference Roslyn cannot
  checksum, and one of them made `find_usages` - and `find_usages impact=true`, `get_symbol
  usages=true` and `find_implementations` with it - answer `ERROR InvalidArgument:
  InvalidOperationException: Unexpected value '...UnresolvedAnalyzerReference'` on a symbol id that
  `get_symbol_source` and `rename_symbol` resolved in the same session. Reported from a 148-project
  WPF solution, where it forced a fallback to `search_text` for the one job no text search replaces.
  `AnalyzerRebind` now drops any reference that names a file that is not on disk - they contribute no
  analyzers - and `workspace_status` reports the degradation instead of leaving it to be guessed.
  Covered by `AnalyzerGapE2ETests` against the new `fixtures/AnalyzerGapSolution` and by
  `AnalyzerRebindTests.Rebound_ForAReferenceThatNamesAFileThatIsNotOnDisk_DropsIt`.
- **`find_implementations` no longer answers `0` for a base class.** Roslyn's
  `FindImplementationsAsync` finds implementers of an *interface* only, so a class with three derived
  types answered a bare `0 implementations` - indistinguishable from "nothing derives from this", and
  a confident wrong answer of exactly the kind this project refuses to give. It now unions derived
  classes (transitively) and member overrides with the interface implementations, which is what its
  own description always claimed. Covered by
  `NavigationToolsE2ETests.FindImplementations_ForABaseClass_NamesEveryDerivedTypeTransitively` and
  `NavigationToolsE2ETests.FindImplementations_ForAnAbstractMember_NamesTheOverride`.
- **A rollback no longer advertises a retry parameter the rejecting tool refuses.** An `add_member`
  `CompileRegression` printed `fix=["<index>=<corrected declaration>"]`, which only `replace_symbol`
  accepts, so the advertised retry answered `unrecognized fix` and cost a full re-send of the
  payload; `add_member`'s two-slot target list also made a single-declaration call take the plural
  wording. The note is now written per tool by `RetryNote` and keyed on the held payload count, and
  the new census `RetryNoteTests.EveryRetryNote_NamesOnlyParametersItsToolDeclares` fails on any note
  that names a parameter its tool does not declare, with
  `EveryToolThatCanHoldARejection_HasItsOwnRetryNote` closing the other direction.
- **An outline no longer drops a parameter's attributes.** `get_type_outline` printed
  `TryGetCachedTitle(AlgoId id, out string? title)` for a member declared with
  `[NotNullWhen(true)] out string? title`, and an outline signature is what gets re-typed into
  `replace_symbol` - so the loss silently changed nullable flow at every call site. `SymbolFormat`
  now rebuilds the parameter list when a parameter carries an attribute the display format does not
  already imply. The arguments are **elided past 40 characters** (`[Description(...)]`) so restoring
  them cannot multiply an outline of a file whose every parameter carries a long attribute, and every
  literal goes through `SymbolDisplay.FormatLiteral`, so a quote or a newline inside an attribute
  argument can neither break re-typing the signature nor split one outline record across two lines.
  Covered by `NavigationToolsE2ETests.GetTypeOutline_ForAParameterCarryingAnAttribute_KeepsTheAttribute`,
  `NavigationToolsE2ETests.GetTypeOutline_ForAParameterAttributeWithALongArgument_ElidesTheArgumentInsteadOfInliningIt`,
  `NavigationToolsE2ETests.GetTypeOutline_ForAParameterAttributeCarryingAQuote_EscapesItAndKeepsOneRecordPerLine`
  and the no-attribute control
  `NavigationToolsE2ETests.GetFileOutline_ForAParameterWithoutAttributes_LeavesTheSignatureUnchanged`.

### Added

- **`replace_symbol` takes `addBefore=`, `addAfter=` and `addPosition=`** to place the members `add=`
  adds, instead of always appending them to the end of the containing type - reported after two
  helpers landed below `OnDispose` at the tail of a 450-line class and were flagged in review. The
  names are spelled apart from `add_member`'s `before=`/`after=`/`position=` so every refusal names a
  parameter the tool actually declares, and a placement passed without `add=` is refused rather than
  silently ignored. An anchor that resolved before the replacement and no longer does after it -
  because the replacement renamed the member it named - is **refused**, not quietly appended at the
  end of the type, which would have reproduced the very placement the feature exists to prevent.
  Covered by `CompileGateE2ETests.ReplaceSymbolWithAddAfter_LandsTheHelperBelowTheNamedMember`, its
  no-placement control, and
  `CompileGateE2ETests.ReplaceSymbolWhoseAddAnchorTheReplacementRenamesAway_IsRefusedInsteadOfAppendingAtTheEnd`.
- **`replace_symbol`'s advertised schema, the shared `usings=`/`retryWith=`/`fix=` help and `SKILL.md`
  were compressed to pay for all of the above.** Three new parameters and four new behaviours to teach
  put `replace_symbol` at 1 200 tokens against its 1 024 cap and the skill at 27 714 against 27 200;
  both budgets are enforced, neither was raised. The wording is terser and no capability, default or
  caveat was dropped - `ToolCensusE2ETests.EveryAdvertisedTool_FitsInItsSchemaBudget` and
  `DocsCoverageE2ETests.TheShippedSkill_StaysWithinItsTokenBudget` hold the line at the old numbers.
- **`workspace_status` and `load_workspace` report unresolved analyzer references.**
  `analyzers=N unresolved in M project(s)` plus up to five workspace-relative paths, so a degraded
  workspace is legible rather than guessable. Covered by
  `AnalyzerGapE2ETests.WorkspaceStatus_WithAnUnresolvedAnalyzerReference_SaysHowManyWereDropped`.

## [0.66.0] - 2026-09-19

> **Tool removal and response-format changes (MAJOR under this project's rules; on 0.x the MINOR
> segment carries it).** `explore_symbol` and `impact_of` are GONE - both measured at 0 calls in
> 10 118 across 115 sessions for the third consecutive scan - and their behaviour now rides on
> `get_symbol usages=true` and `find_usages impact=true`. The advertised surface is 86 tools. Three
> response formats also moved: a clipped listing gains `- M NOT shown`, a collapsed wide type answers
> its member NAMES instead of only a count, and `analyze`, `get_diagnostics`, `gate dryRun=true` and
> `load_workspace` may replay a previous identical answer under a `NOTE <tool> UNCHANGED` line.

### Removed

- **`explore_symbol` and `impact_of` are gone; `get_symbol usages=true` and `find_usages impact=true`
  answer exactly what they answered.** Both were called **0 times in 10 118 terse calls across 115
  sessions** - the third consecutive zero, and the closing condition **I259** ("a rate still at zero
  deletes them") and **I323** each wrote for themselves - while 52 of 88 tools were called at all and the
  vendor's own tool-search guidance puts selection accuracy in decline past 30-50 tools. The two
  behaviours were not dropped, only moved onto tools an agent already reaches for, where they need no
  discovery of their own; the `explore_symbol` steer and its `ExploreSteer` tracker went with them. The
  advertised surface is **86 tools**. Covered by the reworked `ExploreToolsE2ETests`,
  `NewToolEdgeCaseE2ETests` and
  `TokenBudgetE2ETests.GetSymbolWithUsages_OnTheWidestSymbol_StaysUnderItsBudget`.

### Added

- **`get_symbol usages=true` and `find_usages impact=true` answer what a symbol IS and what changing it
  would reach.** They are exactly what `explore_symbol` and `impact_of` answered, moved onto the two
  tools an agent already reaches for - so the capability needs no discovery of its own. `find_usages
  impact=true tests=true` still names the test classes as ready `run_tests test=` arguments, and a
  `get_symbol` carrying `symbolIds=` keeps describing every id rather than exploring one. Covered by the
  reworked `ExploreToolsE2ETests`.


- **A rolled-back `write_text` holds its content under a `retryWith` token, and the retry takes
  `usings=`.** 77 of 79 `write_text` rejections offered no token, and `write_text` re-paid **465 401
  characters (~116 350 tokens)** of rejected payload in one week - a mean 7 382 characters per
  `CompileRegression` over 39 of them, the largest single re-paid class in the corpus. The rejection now
  ends with the same `retryWith=rN` line the symbol editors print, and `write_text retryWith="r3"
  usings=[...]` replays the held content with those directives added - so the `CS0246` rollback that
  motivated the row is one token instead of one whole file. A path passed on the retry outranks the held
  one, and a token issued in another workspace is still refused by root. Covered by
  `FileToolsE2ETests.WriteText_WhenTheCompileGateRollsItBack_HoldsTheContentSoTheRetryIsATokenAndAUsing`.

- **`analyze baseRef=` and `gate baseRef=` report only what the working tree changed against that ref.**
  `analyze changed=true severity=info` answered 43 records of which 42 were pre-existing findings on files
  the task had only appended to, and `gate changed=true` answered `remaining=226` the same way - so two
  ~2 500-token responses were paid to find one 40-token finding, and a `FAILED` verdict meant nothing.
  A finding is now kept when its line falls inside a hunk `git diff --unified=0 <ref>` reports, a file git
  does not track counts WHOLE so a brand-new file is never mistaken for pre-existing work, a record whose
  position cannot be located is kept rather than hidden, and the rest fold to one
  `N pre-existing finding(s) ... against <ref>` line that is printed only when there are any. It is opt-in,
  so no existing call changes. Covered by
  `AnalysisToolsE2ETests.Analyze_WithBaseRef_KeepsWhatTheWorkingTreeChanged_AndCountsThePreExistingRest`
  and the `TouchedLinesTests` set.

- **`workspace_status guard="<command>"` answers what the `PreToolUse` guard would do with a shell
  command, executing nothing.** Settling whether the guard still denies a piped `grep` took two `Bash`
  calls that actually RAN the command, because `ToolGuard.Inspect` was reachable only from a unit test
  and `doctor` probes a fixed six-command set. Running a command to find out whether it is allowed is
  the one experiment that cannot be run on a command with side effects. The answer is `guard ALLOWED`
  or `guard DENIED` with the reason, the replacing call and any rewrite, judged in the workspace's own
  directory so the cwd-scoped rows resolve the way they do in a real hook. Covered by
  `BacklogClosureE2ETests.WorkspaceStatus_WithGuard_JudgesAShellCommandWithoutRunningIt`.

- **`edit_text replaceAll=true` replaces every occurrence of one anchor in a single pass.** An anchor
  that repeats N times cost N sequential calls, each re-sending the whole before-and-after pair, because
  `edits=` refuses two entries addressing occurrence 1 and 2 of the same anchor - and it refuses them for
  a good reason, since entries apply against the text the previous one produced. One pass does not have
  that problem: the replacement is built in ONE forward pass over the matches, so a file is copied once
  however many land, and an anchor matching more than 500 times is refused rather than replaced. Refused
  beside `occurrence=` or `section=`, each naming which to drop. Covered by
  `EditText_WithReplaceAll_ReplacesEveryOccurrenceInOneCall_AndIsRefusedBesideAnOccurrence`.

- **`write_text delete=true recursive=true` removes a directory and everything under it.** A non-empty
  directory was refused and nothing else here removed one, so cleaning up a fixture or scratch folder
  fell back to `Bash rm -rf` - a built-in fallback a tool could have served. The delete stays inside
  the workspace root - and the root ITSELF, or anything inside a `.git` directory, is refused whatever
  `force=true` says - a tree holding a file this workspace compiles is refused naming those documents
  unless `force=true`, the verdict counts what went as `files=N`, and `dryRun=true` previews it without
  removing anything. Covered by
  `WriteText_WithDeleteAndRecursive_RemovesTheWholeTree_AndRefusesOneHoldingADocumentThisWorkspaceCompiles`.

- **`add_member typeSymbolIds=[...]` paired with `declarations=[...]` adds a member to SEVERAL types as
  ONE compile-gated edit.** Adding a member to an interface and its implementers was four calls - the
  rejected `add_member`, a retry with `allowErrors=true`, then one `add_member` per implementer - and
  the tree did not compile in between, so any concurrent build was red for the whole window. The pair
  is positional, at most 20 entries, applied across every file the types live in as one edit, so the
  intermediate state never exists. `declaration=` or `path=` beside it is refused rather than silently
  dropped, unpaired arrays are refused naming both counts, and a blank id is refused by name. The
  `CS0535`/`CS0534` rollback now names this call instead of the old four-step sequence. Covered by
  `AddMember_WithTypeSymbolIdsPairedWithDeclarations_LandsInEveryTypeAsOneEdit`,
  `AddMember_WithUnpairedTypeSymbolIdsAndDeclarations_IsRefusedNamingBothCounts`,
  `AddMember_WithTypeSymbolIdsBesideASingularDeclaration_IsRefusedRatherThanDroppingIt`,
  `Unimplemented_ForAddMember_NamesTheOneCallThatLandsTheInterfaceMemberAndEveryImplementation` and
  `Unimplemented_ForAToolThatHoldsARetryToken_NamesTheTokenAndThenTheBatchThatLandsTheImplementations`.
- **`workspace_status tools=true` prices every advertised tool's schema.** One line per tool -
  `perTool=<n> advertised, schema tokens descending`, then `  <tool> <tokens>` - measured over the
  whole schema, name, description and every parameter description. Trimming descriptions under a token
  cap previously ran as a binary search of eight edits and four whole build-and-test rounds, because
  the only instrument was a census test that had to be written first. Covered by
  `WorkspaceStatus_WithTools_PricesEveryAdvertisedToolSoADescriptionEditNeedsNoBuildRound` and
  `WorkspaceStatus_WithoutTools_PricesNothingPerTool`.

### Changed

- **Three constants repeated on the success path are shorter or gone.** Measured with `tiktoken` over
  360 014 characters of the 15 widest real responses: the `.cs` outline NOTE cost ~69 tokens on 60 calls,
  the `tools=<family> hidden ...` clause ~37 tokens on 71, and `analyze`'s `one record per id and
  message` 9 tokens on 109 calls - 42 of which had nothing to fold. The outline note now names the two
  calls and nothing else, the hidden-tools clause keeps only the part that changes what an agent does,
  and `analyze` drops the folding explainer when it folded nothing.

- **A clipped listing says how many records are MISSING, and the three fact-listing tools come back
  whole up to twice their cap.** 968 truncation steers were measured, and the agent's next call was a
  DIFFERENT tool 820 times (84.7%) against 131 narrowed re-queries - worst exactly where the record is a
  fact rather than a sample: `find_usages` 19 moved on and **0** re-queried, `resx_find` 17/**0**,
  `changed_files` 118/6. So a clipped list was being read as the whole answer. Every clipped summary now
  reads `N/T unit truncated - M NOT shown - narrow with ...`, and `find_usages`, `resx_find` and
  `changed_files` use a new `ResultCap.Whole` band that returns the list entire up to 2x the cap instead
  of the flat 10% slack - but only where the cap is the tool's own default, so a `maxResults=` you pass
  is still exactly your bound. Covered by `ResultCapTests.Whole_KeepsTheWholeListUpToTwiceTheCap` and its
  `CappedWhole` cases.

- **Where no `.editorconfig` sets `indent_style`, `format` and `cleanup` follow a ReSharper
  `*.sln.DotSettings` instead of Roslyn's defaults.** A repository whose convention lives only in
  DotSettings had its whitespace rewritten against the wrong convention, and the note only said so after
  the diff existed. The nearest `*.sln.DotSettings` at or above the file is read for `USE_TABS_ONLY` /
  `USE_TABS` and `INDENT_SIZE` - matched by key suffix, so the section path a ReSharper version chooses
  does not matter - and those become the formatter's `UseTabs`, `IndentationSize` and `TabSize`. The note
  now names the file that governed instead of saying DotSettings is not read. Line endings needed nothing:
  every writer already adopts the file's own dominant ending. Covered by `DotSettingsFormatTests`.

- **The unchanged-run memo reaches past the build family: `analyze`, `get_diagnostics`,
  `gate dryRun=true` and `load_workspace` now replay their previous answer.** `UnchangedRun.Replay` had
  exactly one call site, so `analyze` 42, `gate` 37, `load_workspace` 22 and `get_diagnostics` 17
  byte-identical duplicates all re-ran in full - and `load_workspace` was re-issued with identical
  arguments 17 times in ONE session at a p50 of 48 236 ms. The read-only family replays the payload
  VERBATIM with a `NOTE <tool> UNCHANGED` line under it, so the answer an agent acts on is unchanged and
  only the wall clock goes; the memo is keyed on the same "nothing written and no watcher event since"
  stamp the build family uses, taken again after the run so a first load memoizes the state it produced.
  Only read-only modes are enrolled - `gate` without `dryRun`, `format`, `cleanup` and a
  `load_workspace reload=true` write, so they always run; `analyze sinceLast=true` is stateful and always
  runs, and so is any `analyze`/`gate` carrying `baseRef=`, because a commit moves git state with nothing
  written and the stamp cannot see it. `RunStamp` and `ReplayGate` now hold what `BuildTools` used to hold privately. Covered by
  `AnalysisToolsE2ETests.Analyze_RepeatedWithNothingWrittenInBetween_ReplaysThePreviousAnswerInsteadOfRunningAgain`.

- **A verbose whole-file `.cs` read ends with what it cost against what the outline would have cost.**
  `read_text verbose=true` was 872 of 1 511 calls (57.7%) and `read_text` remains the largest payload
  tool at 4 931 characters per call, while `verbose=true` is the documented opt-out of the `.cs` outline
  default - so the choice was being made 872 times a week with the price of the alternative invisible.
  Both numbers are now measured on the actual payloads, never estimated, and the note rides only on a
  read that asked for the whole file. Covered by
  `FileToolsE2ETests.ReadText_ForAWholeVerboseCSharpFile_PricesTheOutlineItOptedOutOf`, which asserts a
  line-ranged read is not priced and that the outline's number is the smaller one.

- **A type wider than the 40-member cap answers its grouped member NAMES instead of only a count.**
  `get_file_outline` said `51 members - contains= or all=true`, which is a refusal without a suggestion:
  the caller does not yet know what to contain-match on - that is the question they came to ask - so
  learning the shape of one 660-line file cost five calls and ~6 000 tokens of line ranges and symbol
  batches. The collapsed form now prints one line per accessibility carrying the member names, no
  signatures and no positions, which is a fraction of the full outline and enough to choose `contains=`
  or a `symbolIds=` batch in ONE more call. Covered by
  `NavigationToolsE2ETests.GetFileOutline_ForATypeWiderThanTheMemberCap_AnswersGroupedNamesInsteadOfOnlyACount`,
  which also asserts the grouped outline costs under a third of the full one.

- **A `write_text files=` entry carries its own `force`, and the refusal names every C# path in the
  batch rather than the first.** `force` was top-level only, so a batch carrying two `.cs` files was
  refused `'...EditPulse.cs' is a C# file` and the whole batch - file bodies included - was re-sent with
  `force=true` for the sake of a flag. `edit_text edits=[...]` entries already carried their own `force`;
  the two batch writers now agree. Covered by
  `WriteText_WithAPerEntryForce_LandsACSharpEntryBesideAMarkdownOneAndNamesEveryUnforcedPath`.

- **A build or test call issued while this process is already running one for the same solution answers
  `ERROR RunInFlight` immediately, naming that run, its scope and its age.** A scoped `run_tests` issued
  beside a whole-solution one used to spend 14.2 s building into its own file locks and then answer
  `MSB3027 ... locked by .NET Host` plus five candidate holder processes - every one of them its own run.
  The server started that run, so the caller never had to go process-hunting: `build`, `run_tests`,
  `rerun_failed`, `list_tests` and `clean` now register with `ActiveRuns` for the solution they target
  and release it in a `finally`. A run over a DIFFERENT solution is unaffected, and the holder scan
  remains the right answer for a holder this process did not start. Covered by
  `ActiveRunsTests.TryEnter_WhileARunIsStillInFlightForTheSameSolution_RefusesAndNamesTheRunThatHoldsIt`,
  `TryEnter_ForAnotherSolution_IsUnaffectedByTheRunInFlightOverTheFirst` and
  `ChangedTestSelectionE2ETests.ASecondRunIssuedWhileOneIsStillInFlight_NamesTheRunThisProcessStarted_InsteadOfBuildingIntoItsLocks`.

- **A project that loads with zero documents AND globs its sources is now a load failure, not a silent
  empty project.** The glob test is what keeps a resources-only or `EnableDefaultCompileItems=false`
  project - empty on purpose - out of the failure channel. A
  contended design-time build on a two-core CI runner produced a project with no syntax trees, and the
  only symptom three asserts later was an analyzer that "found nothing" - which reads as a regression in
  the shadow-copy loader rather than as a failed load. `failures=` now counts it and names the project,
  so the load says what happened where it happened. Covered by
  `Failures_NamesTheProjectThatLoadedWithNoDocuments_AndLeavesThePopulatedOneAlone` and
  `Failures_WhenEveryProjectCarriesADocument_ReportsNothing`.

- **An `add_member` anchor resolves the spelling a read tool prints, and adjacent overloads need no
  parameter list at all.** `before=`/`after=` are matched through four tiers - exact ordinal, then
  whitespace-insensitive, then structural with parameter names and nullable annotations dropped, then
  the bare name - and a tier wins only when its matches form a contiguous run. So
  `after="Reconcile"` places the member below the last of three adjacent overloads instead of refusing,
  and `after="Reconcile(Order, decimal)"` - the spelling `get_file_outline` prints - resolves without
  the exact signature. Overloads that sit apart in the file are still refused, and the refusal now says
  so. New span-based `AnchorSignature` canonicaliser. Covered by
  `AddMember_AnchoredOnAnOverloadedNameWhoseOverloadsSitTogether_PlacesItInsteadOfRefusing`,
  `AddMember_AnchoredOnTheSpellingAnOutlinePrints_ResolvesTheOverloadWithoutTheExactSignature`,
  `AddMember_AnchoredOnANameTheTypeDoesNotDeclare_IsStillRefusedByName`,
  `Canonical_Structurally_ResolvesTheSpellingAnOutlinePrints`,
  `Canonical_Structurally_StillSeparatesDifferentParameterLists` and
  `Canonical_AtTheSpacingTier_KeepsTheNullableAnnotationThatPicksAnOverload`.
- **A red `run_tests` verdict ends with the `rerun_failed` call for the failures it just named** -
  `next: rerun_failed tests=["A", "B"]` up to ten names, and the bare `rerun_failed` past that.
  `rerun_failed` was called **0 times in 10 118 terse calls across 115 sessions** while `run_tests`
  answered red 529 times at a mean 57.0 s; this is the response-side hand-over that moved
  `diff_symbols` off zero. A green run offers nothing. Covered by
  `RenderTest_ForARedRun_EndsWithTheRerunFailedCallForTheTestsItJustNamed`.
- **The `STALE` marker names the documents that moved**, up to three, workspace-relative, in
  parentheses after the count. `EditPulse` remembers the last eight material writes with their
  counter position, `EditGate` bumps per changed document rather than by count, and `StaleRun`
  relativises against the loaded workspace roots. A count alone left the caller re-running a build
  measured at ~4 minutes, or ignoring the marker. Covered by
  `Since_NamesTheDocumentsWrittenAfterTheWatermark_SoTheStaleLineIsActionable`.
- **A rollback whose every new error is an unassigned new field names the one call that lands both** -
  `the new field is never assigned: <field> - send it in the SAME edit as the member that writes it:
  replace_symbol symbolId="<that member>" add=["<this field's declaration>"]`. `CS0649` and `CS0169`
  on a field the edit itself introduces used to fall through to the generic remedy, costing two
  rejected calls and two re-sent declarations for every counter, cache or memo added to an existing
  type. The four rollback hint kinds moved into one `RollbackHints` record, so
  `Errors.CompileRegression` takes it instead of five nullable lists. Covered by
  `CompileRegression_ForAFieldThisEditAddsWithNoWriter_NamesTheOneCallThatLandsBoth`,
  `CompileRegression_ForAFieldRejectedByAToolThatCannotBatchASymbolEdit_DoesNotNameReplaceSymbol`,
  `CompileRegression_WithNoHint_KeepsTheGenericRemedy` and
  `CompileRegression_WhenSeveralHintsAreSet_PrefersTheMoreSpecificOne`.
- **The `resx_set` batch steer names the 10-file cap and costs the run** - `the cap is 10 files per
  call, so 46 cultures is 5 calls, not 46`. It is the one tool whose measured run length (46
  consecutive calls, `files=` unused on 99 of 106) exceeds its own cap. Covered by
  `Steer_ForARunOfResourceWrites_NamesTheTenFileCapSoALongRunIsCostedBeforeItStarts`.

### Fixed

- **A UTF-16 file carrying NO byte order mark is decoded instead of being refused as binary.** 0.65.0
  fixed only the mark-carrying case, which is what the field report happened to carry; a hand-authored
  UTF-16 template or resource file without one still had no tool to read it and still forced a shell
  round trip. When a probe has no mark, every zero byte sits at the same offset of a pair and the other
  half of every pair is printable, the file is read as UTF-16 of that endianness and the response ends
  with `HEURISTIC decoded as utf-16...`. The test is strict on purpose - one non-printable pair and the
  file is still refused - so a real binary is never served as mojibake, and nothing about writing
  changed. Covered by `Utf16WithoutMarkTests` and
  `FileToolsE2ETests.ReadText_ForAUtf16FileWithNoByteOrderMark_DecodesItInsteadOfRefusingItAsBinary`.

- **`cleanup fix=all` no longer withholds `CA1822` on a `protected` member of a `sealed` or `static`
  type.** `VisibleShapeFixes.Visible` treated `protected` as externally visible at every level, so a
  member nothing can derive from - and therefore nothing outside can reach - was reported `UNFIXED`
  for no benefit, leaving the user to apply the fix by hand. Reachability is now decided per symbol:
  `Public` always, `Protected` and `ProtectedOrInternal` only when the containing type is neither
  sealed nor static. The fail-safe direction is unchanged. Covered by
  `Visible_FollowsWhetherAnythingOutsideTheAssemblyCanActuallyReachTheMember`.
- **`changed_files` derives each untracked file's top directory once instead of twice.** `Tally`
  counted per directory and `Fold` then re-derived the same directory per file, so the prefix walk ran
  `2N` times for `N` untracked files - 560 comparisons on a 280-file working tree, on the tool's
  most-called path. `Tally` now returns the per-file prefix lengths it already computed and `Fold`
  slices with them. Behaviour is unchanged.

## [0.65.0] - 2026-09-18

### Fixed

- **`cleanup fix=all` no longer flips an externally visible instance member to `static`.** Reported
  against 0.63.0 from a 149-project solution: `gate changed=true` applied `CA1822` to
  `public string BalanceString => ...` on a Razor report model, the gate's own verdict stayed clean,
  and the statement export then failed at RazorEngineCore template-compile time - on the user's export
  click. The C# compiler, the build, the analyzers and this server's compile gate are all blind to it,
  because the only consumer is `@Model.BalanceString` in a `.cshtml`. `fix=all` now withholds a fix
  whose id is in `VisibleShapeFixes` (today `CA1822`) on a member that is externally visible - the
  member and every containing type `public`, `protected` or `protected internal` - and reports the
  withheld occurrences as `UNFIXED CA1822 xN` with the reason instead of applying them silently. A
  `private` or `internal` member is still flipped, and `gate` inherits the behaviour because it runs
  `cleanup fix=all`. Two modes never withhold: `fix=analyzers` and `fix=ci`, which exist to mirror
  `dotnet format analyzers` byte for byte, and **`cleanup verify=true`**, so a verify can never answer
  clean where the ubuntu format leg would go red. `gate` withholds under `dryRun=true` as well, so its
  preview is exactly what it writes. Covered by
  `Cleanup_WithAllFixes_WithholdsTheStaticFlipOnAnExternallyVisibleMember`,
  `Cleanup_WithAllFixes_StillFlipsAMemberNothingOutsideTheAssemblyCanReach`,
  `Cleanup_WithAnalyzerFixes_MirrorsCiAndStillFlipsTheExternallyVisibleMember`,
  `Cleanup_WithAllFixesUnderVerify_WithholdsNothingSoItCannotHideARedCiLeg`,
  `WithholdsVisibleShapeFixes_IsOnOnlyWhereTheModeWritesAndDoesNotMirrorCi`,
  `WithholdsVisibleShapeFixes_ForTheRequestGateBuildsUnderDryRun_StaysOnSoThePreviewMatchesTheWrite` and
  `Cleanup_WithFixAll_WithholdsTheStaticFlipOnAPublicMemberButNotOnAnInternalOne`.
- **`read_text` served a UTF-16 file as `ERROR InvalidArgument: ... looks binary`.** The binary probe
  looked for a zero *byte*, which every UTF-16 or UTF-32 encoding of ASCII text carries, so a
  legacy-encoded `.cshtml` - 17 820 bytes of pure text - was unreadable and editing it fell back to
  shell round trips with no `.cshtml`-capable tool to route to. The probe now reads the byte order
  mark first and looks for a zero *code unit* of that encoding, so UTF-16 LE/BE, UTF-32 and UTF-8-BOM
  text is served while a real NUL still refuses. A BOM-less UTF-16 file is still refused, because
  nothing distinguishes it from binary. Covered by
  `Reject_ForTextCarryingAByteOrderMark_ServesItInsteadOfCallingItBinary`,
  `Reject_ForUtf16TextHoldingARealNullCharacter_RefusesIt`,
  `Reject_ForBytesWithNoByteOrderMarkAndANullByte_StillRefusesThem` and
  `ReadText_ForAFileCarryingAUtf16ByteOrderMark_ServesItInsteadOfCallingItBinary`.
- **The `STALE n document(s) changed after this run started` marker counted documents no build reads.**
  A `SolutionTests` run came back `STALE 1` where the only concurrent edit was a repo-root markdown
  working note, and re-running that verdict cost about four minutes of solution build. `EditPulse`
  now keeps two counters: `Changed` still counts **every** write, so the `build UNCHANGED` /
  `run_tests UNCHANGED` memo and the build cache key cannot go stale on a markdown file a project
  embeds; `Material` skips `.md`/`.markdown` and is what the STALE marker reads. Covered by
  `ChangesABuild_TreatsOnlyAMarkdownWorkingNoteAsImmaterial`,
  `Bump_ForAMarkdownWorkingNote_MovesTheWriteCounterButNotTheOneStaleReads` and
  `Bump_ForADocumentABuildReads_MovesBothCounters`.

### Added

- **A rollback whose every new error is a missing implementation (`CS0535`/`CS0534`) names the types
  that owe it, and the sanctioned sequence.** `add_member` on an interface with two implementers cost
  a rejected call plus three more to recover, and the generic remedy named none of it. The remedy now
  reads `the new member is declared in no implementation: <types>` followed by the one shape that
  works when the member cannot exist on both sides at once - retry with `allowErrors=true` and the
  `retryWith` token to land the declaration, then one `add_member` per named type - and the
  `add_member` description says the same thing. It rides on the `dryRun=true` preview as well as on
  the real rollback, so the cheap call is the one that answers. This joins the `CS0246` → `usings=`
  and `CS7036` → callers remedies. Covered by
  `AddMember_OnAnInterfaceWithImplementations_NamesThemAndTheSanctionedSequence`,
  `AddMember_OnAnInterfaceWithImplementations_NamesThemInTheDryRunPreviewToo`,
  `Unimplemented_ForAToolThatHoldsARetryToken_NamesTheTokenAndThenTheBatchThatLandsTheImplementations` and
  `Unimplemented_ForAToolThatCannotHoldOne_TellsItToSendTheMembersInTheSameEdit`.

### Changed

- **Every writer round-trips a file's byte order mark instead of re-encoding it as UTF-8.**
  `AtomicWrite.EncodingOf` read three bytes and answered UTF-8 with or without a BOM; it now reads
  four and answers UTF-16 LE/BE, UTF-32 LE/BE or UTF-8 as the file itself is encoded. A `.resx`,
  `.csproj`, `.xaml` or `.cshtml` that was UTF-16 stays UTF-16 where it previously became UTF-8. A
  file that does not exist yet still answers UTF-8 with no BOM, so no write stamps a mark onto a file
  that had none. Covered by
  `EncodingOf_ForAFileWithAUtf16ByteOrderMark_RoundTripsItInsteadOfRewritingItAsUtf8`.
- **The batch steer fires once per run, not on every call after the second.** A run of six
  `add_member` calls printed five `N add_member calls in a row` lines; the advice is worth reading
  once. It now rides only on the call that reaches the threshold, and the run still resets on a
  different tool or on a call that already batched. Covered by
  `Steer_SaysNothingUntilTheSecondCallOfTheSameTool_AndNothingAgainAfterIt` and
  `Steer_ForARunFarLongerThanTheThreshold_SteersOnceRatherThanOnEveryCall`.

## [0.64.0] - 2026-09-18

### Added

- **`.terse.json` is a cascade now, with a user-wide file at the top of it.** The server reads every
  `.terse.json` from the home directory (`$TERSE_HOME`, else the user profile) down through the
  repository root to the directory it runs in, and the **nearer file wins per setting** - the way
  `.editorconfig` cascades - so a setting a project does not declare keeps the value the file above it
  gave it. Both halves cascade: the `policy` rules, and the `tools` narrowing the `PreToolUse` guard
  reads. Previously only the single nearest file was read and the walk never left the repository, so
  there was no way to state a standard once for every repository. Resolution is `TerseConfigFile.Chain`,
  the two parsers take the accumulated options as a seed, and the policy cache keys on every file of the
  chain and its timestamp, so editing any of them is picked up with no reload. Covered by
  `Chain_ListsTheHomeFileFirstAndTheNearestFileLast`,
  `Chain_WithAFileAboveTheRepositoryRoot_LeavesItOutAndKeepsTheHomeFile`,
  `Chain_WithNoFileUnderTheRepository_StillCarriesTheHomeFile`,
  `Parse_WithAParentThatSetTheThreshold_KeepsItWhereTheNearerFileDoesNotDeclareIt`,
  `Parse_ForANearerFileWithNoPolicySection_KeepsTheParentPolicyUntouched`,
  `Parse_WithANearerFileThatReAdvertisesAToolTheParentHid_TakesTheNearerOne`,
  `AddMember_WithACommentWhereTheHomeConfigRejectsThem_IsRolledBackInASolutionCarryingNoConfigOfItsOwn`
  and `AddMember_WithASuffixOnlyTheHomeFileDeclares_IsRejectedBecauseTheProjectFileInheritsIt`.
- **`TERSE113 xmlDocs` - the code policy's second rule that is ON with no `.terse.json` at all.**
  `TERSE112` deliberately never flags a `///` block, so an agent told to stop writing comments writes
  XML documentation instead and the noise lands anyway. The new rule counts the doc block the same way
  `TERSE112` counts a comment, and carries the same `warn` default: the edit lands and answers
  `WARNING policy  TERSE113 ...`. They are separate keys, so
  `{"policy":{"rules":{"comments":{"action":"reject"},"xmlDocs":false}}}` is a documented public API
  with no prose comments, and `"xmlDocs":{"action":"reject"}` is the opposite. Covered by
  `Inspect_ForAnXmlDocBlock_ReportsItUnderTheXmlDocsRule`,
  `Inspect_ForAPlainCommentUnderTheXmlDocsRule_ReportsNothing` and
  `Inspect_WithNoCheckedInPolicy_ReportsAnXmlDocTheSameWayAsAComment`.
- **`terse install` writes the home `.terse.json`, and every later `terse serve` tops it up.** The
  installed file declares **every** rule at its own default action and limit, plus `cognitiveThreshold`
  and `allowOverride`, so the policy a user gets is visible and editable rather than implied. A file
  that already exists is never rewritten wholesale: only the rules it does not declare are added, which
  is how a rule a new version introduces - `TERSE113` being the first - reaches an existing user at its
  default instead of silently missing. A file that is not JSON, or whose `policy` is not an object, is
  left alone. `serve` only tops up a file that exists; it never creates one. Covered by
  `Render_DeclaresEveryRuleAtTheDefaultItsOwnCatalogueCarries`,
  `TopUp_ForAFileMissingARule_AddsItWithoutTouchingWhatIsAlreadyDeclared`,
  `TopUp_ForAFileThatAlreadyDeclaresEveryRule_ChangesNothing`,
  `TopUp_ForAPolicyThatIsNotAnObject_LeavesItAlone`,
  `Install_WritesAHomePolicyConfigCarryingEveryRuleAtItsDefault` and
  `Install_ForAHomeConfigThatAlreadyDeclaresARule_KeepsTheDeclaredValueAndAddsTheRest`.


### Changed

- **Every policy rule now defaults to `warn`; none rejects out of the box.** Eight of the fourteen
  carried `reject` as their default action, so declaring a `policy` section - or letting `terse install`
  write the home file - turned eight refusing rules on at once. A rule that refuses an edit is now
  always something the user asked for: `"rules":{"methodNameLength":{"action":"reject"}}`, or
  `"action":"reject"` for the lot. `chainedReferences` stays off. Covered by
  `All_CarriesNoRuleThatRejectsByDefault`.
- One token ratchet moved: `SKILL.md` 25 900 -> 26 200 (**measured 26 029**), for the cascade, the
  install top-up and `TERSE113`. The budget exists to stop SILENT growth, not a measured one.
- **A config file that cannot be read no longer claims to have turned everything off.** With a cascade
  a broken nearer file leaves the files above it in force, so `policy could not be read - ...; policy is
  off` and `could not be read - ...; it narrows nothing` were both false whenever a parent had already
  configured something. Each now says which it is - `the rules already in force still apply` /
  `the narrowing already in force still applies` - and a failure no longer resets the accumulated
  options to nothing.
- **An ignored key names the file that declared it.** With several files in the chain the notice used
  to prefix every ignored key with the NEAREST file's path, sending the user to edit a file that did
  not contain the key. Each key is now recorded as `<path>: <key>` where it was read, and the notice no
  longer prefixes a path of its own.


### Fixed


- **A one-line trivia block no longer measures two lines.** A `///` block's span includes the line
  break that ends it, so the first `TERSE113` finding read `2 XML doc line(s)` for a single line. A
  span ending at column 0 of the following line no longer counts that line.


## [0.63.0] - 2026-09-17

### Fixed

- **`find_usages` and `resx_usages` no longer report one record per compilation.** On a multi-targeted
  project Roslyn returns one `ReferencedSymbol` per linked symbol - one per target framework - and each
  of them carries the same source location, so one call site was printed **twice** by `find_usages`
  (`DesktopNLogConfigurator.cs … 29:9, 29:9`) and **four to eight times** by `resx_usages`, which also
  collected the same member from every project compilation before searching. Both now deduplicate by
  source position, keeping the Roslyn-resolved record over a candidate one, so `4 usages` for a single
  call site is no longer possible.
  `MultiTargetE2ETests.FindUsages_OverAMultiTargetedProject_ReportsOneRecordPerSourcePosition` and
  `MultiTargetE2ETests.ResxUsages_OverAMultiTargetedProject_ReportsOneRecordPerSourcePosition` pin it
  against the new `fixtures/MultiTargetSolution`, whose `Multi.Core` targets `netstandard2.0;net10.0` -
  that fixture reproduced 2x and 8x before the fix.
- **`resx_set` no longer demands a `path` it then ignores.** `files=[{path, entries}, ...]` where every
  entry names its own file was refused with `missing path`, and adding a dummy `path=` made the call
  succeed while that file was never written. `path` is now optional, an entry carrying neither its own
  path nor a top-level default is refused **by index**, and a call with neither answers
  `neither path nor files was given`.
  `ResxToolsE2ETests.ResxSet_WithFilesThatCarryTheirOwnPath_NeedsNoTopLevelPath` and
  `ResxToolsE2ETests.ResxSet_WithNeitherPathNorFiles_IsRefusedByName` cover both directions.
- **`designerStale=` is reported once per call, not once per file.** A `files=` sweep across 23 culture
  files of one family printed the same regenerate-the-designer note 23 times; the batch writer now
  folds repeats and `Render` deduplicates its notes, pinned by
  `ResxToolsE2ETests.ResxSet_AcrossSeveralFilesOfOneFamily_ReportsDesignerStaleOncePerCall`.
- **The batching steer no longer fires on a call that is already batching, and names the form that
  fits.** `resx_set`'s plural parameter was recorded as `entries` - a newline-delimited string, not an
  array - so a `files=` call, which is exactly the batch the steer asks for, was counted as an
  unbatched one and answered `2 resx_set calls in a row - pass entries=[...]`: a form that cannot
  express the per-file paths, and whose shape would have silently dropped the `<comment>` a
  localization convention requires. The steer now names `files=[{path, entries}, ...]`, and a batched
  call **resets** the run instead of escalating against an agent that complied.
  `RepeatSteerTests.Steer_ForARunOfResourceWrites_NamesTheCrossFileBatchRatherThanTheSameFileOne` and
  `RepeatSteerTests.Steer_SaysNothingToAnAgentThatIsAlreadyBatching_AndForgetsTheRunItComplied` cover it.
- **A folded untracked row can be opened.** `changed_files` folds a directory contributing more than
  five untracked files into one `dir/** xN untracked` row, but the fold key was always the path's
  **first** segment, so no `path=` could ever break it open - `path="cTrader.Windows/**"` answered the
  same folded row. The fold key is now the first segment **below** the `path=` scope, so passing that
  directory descends one level at a time until the files are listed, and a listing carrying a folded
  row says which call opens it.
  `GitToolsE2ETests.ChangedFiles_FoldsADirectoryContributingManyUntrackedFilesIntoOneRow` asserts both
  the fold and the expansion.

### Changed

- **`cleanup` no longer reorders a file's `using` directives.** `fix=usings` (the default) and
  `fix=all` sorted the whole using block System-first and alphabetically - a rewrite neither
  `dotnet format style` nor `dotnet format analyzers` makes - so `gate` rewrote 11 untouched lines of a
  file whose committed order differed. Unused directives are still removed, and a directive an edit's
  `usings=` adds still lands at its sorted position; what is gone is the sweep over the directives
  already there. `MultiTargetE2ETests.Cleanup_OnAFileWhoseUsingsAreNotSystemFirst_LeavesTheirOrderAlone`
  pins it.
- **`format`, `cleanup` and `gate` say when no `.editorconfig` governs the files they rewrote.** With
  none, the Roslyn formatter applies its own defaults - `unchecked((int) 0x88980406)` becomes
  `unchecked((int)0x88980406)` because the space-after-cast option defaults to false - which may not be
  the repository's convention, and a ReSharper `*.sln.DotSettings` is not read. A run that actually
  rewrote text now ends with `NOTE no .editorconfig governs these files ...`; a run that changed
  nothing says nothing, and neither does a mode that never reformats -
  `cleanup fix=style`, `fix=analyzers` and `fix=ci` apply code fixes only, so a run of theirs that
  changed a file says nothing about whitespace. The probe asks one document per project in scope and
  answers only when EVERY one of them is ungoverned.
  `MultiTargetE2ETests.Cleanup_WhereNoEditorConfigGovernsTheFile_SaysSoInsteadOfRewritingSilently`,
  `MultiTargetE2ETests.Cleanup_ThatActuallyWrites_CarriesTheSameUngovernedNoteAsItsPreview` and
  `MultiTargetE2ETests.Cleanup_InAModeThatNeverReformats_SaysNothingAboutWhitespaceEvenWhenItChangesTheFile`
  cover all three directions.
- **Every advertised tool's schema now fits a token budget.** Two of them - `read_text` at 1687 tokens
  and `write_text` at 1191 - were long enough to arrive **truncated** through a deferred-tool fetch,
  which costs the tokens and hides a parameter. `read_text`, `edit_text`, `replace_symbol`,
  `write_text`, `run_tests`, `add_member` and `search_text` were rewritten down to the point they make
  - about 2900 tokens off every `tools/list` - and
  `ToolCensusE2ETests.EveryAdvertisedTool_FitsInItsSchemaBudget` fails above
  `ToolCensus.SchemaTokenCap`, 1024 tokens per tool over its name, description and schema. Every
  trimmed description still names its plural parameter imperatively, which
  `SchemaCensusE2ETests.EveryToolWithAPluralParameter_NamesItImperativelyInItsDescription` polices.
- **`SKILL.md`'s token budget is raised from 25 200 to 25 900.** The skill grew by the contracts this
  release adds - the usage dedupe, the `using`-order and `.editorconfig` rules, the resx batch's
  `comment=` reach and the folded-row expansion - plus the refusal rules the schema trim moved out of
  the tool descriptions, which had to land somewhere rather than be lost. A shipped skill that does
  not teach a contract is worse than no skill; the additions were compressed before the ceiling moved.

### Added

- **A line of `resx_set`'s `entries=` can carry its own comment.** Written `Key=Value<TAB>Comment` it
  writes that comment for that key and overrides `comment=`, so a batch of **different** keys is
  expressible, not only one key across many locales. `comment=` still applies to the single key, to
  every line of `entries=` and to every file of `files=` - which the schema now says, because the
  affordance existed and nothing documented it.
  `ResxToolsE2ETests.ResxSet_WithATabbedEntryLine_WritesThatLinesOwnCommentAndTheSharedOneElsewhere`
  and `ResxToolsE2ETests.ResxSet_WithFilesAndAComment_WritesThatCommentIntoEveryFileOfTheBatch` cover
  both.

## [0.62.0] - 2026-09-17

### Fixed

- **A hand-formatted `.csproj` survives a new `.cs` file.** `write_text` creating a source file under
  a project that globs its sources lets Roslyn's own apply path write the redundant `<Compile Include>`
  item, and `ProjectFileGuard` restores the original bytes afterwards - but it attributed the rewrite by
  comparing **trimmed lines**, so MSBuild's own reserialization defeated it: a
  `<PackageReference Include="NLog"/>` re-spaced to `... />`, or a multi-line element joined onto one
  line, left the guard unable to attribute the change, and the project file kept both the duplicate item
  (`error NETSDK1022`, a build that dies during MSBuild evaluation, which no semantic compile gate can
  see) and the whole reformat. The attribution is now **structural**: both documents are parsed, the
  `<Compile>` items naming the added files are removed from each, and the rest must be XML-deep-equal -
  so indentation, self-closing spacing, blank lines and attribute wrapping no longer matter, while a
  changed attribute value, a changed comment or any other concurrent edit still refuses the restore. A
  create-then-delete round trip leaves the project file byte-identical too.
- **MSBuild diagnostics from a project that loaded are no longer counted as load failures.** Roslyn
  hands `MSBuildWorkspace` every design-time build message - warning **and** error alike - as one
  `WorkspaceDiagnosticKind.Failure` wrapped in `Msbuild failed when processing the file '...' with
  message: ...`, so splitting on the kind did nothing: a solution whose projects all loaded reported
  `20 load failure(s) in 10 project(s)` over NuGet advisories (NU1903) and target-framework notes
  (NU1701), and this repo's agent instructions say a failed load invalidates every compilation-dependent
  query for that project. The split is now made on the only thing that can be proven - whether the
  project the diagnostic names is in the loaded solution. `failures=` counts the ones that are not;
  everything else is `warnings=`, noted as `N MSBuild message(s) from project(s) that loaded, not load
  failures` and listed only with `verbose=true`. Those lines are prefixed `MSBUILD `, not `WARNING `:
  since Roslyn does not hand over the severity, a real `error NU1605` on a project that still loaded
  sits in that bucket too, and the old prefix asserted a severity nothing here can prove.
- **The guard routes a non-`.cs` `git diff` to `diff_text`, not `diff_symbols`.**
  `git diff -- src/App/App.csproj` was answered `diff_symbols path=src/App/App.csproj`, which maps hunks
  onto C# declarations a project file has none of - a dead end on the one path the command named. A diff
  whose path operand names a **file** - an extension of at most seven lowercase letters or digits, not
  `.cs` - now routes to `diff_text path=...` (`diff_text staged=true ...` for `--cached`) and says why.
  A `.cs` path, a whole-tree diff and a directory still route to `diff_symbols`: `Path.GetExtension`
  answers `.Core` for `src/TerseSharp.Core`, so a looser test would have sent every dotted project
  folder - the normal shape in a .NET tree - to the raw diff this repo calls its most expensive answer.
- **`add_member` no longer adds a blank line before the closing brace.** Inserting a member with
  `before=` or `after=` ahead of an existing member left the type's close brace carrying an elastic
  newline that the inserted-span formatter never normalizes, so every anchored insertion carried one
  unrelated line into the diff - `changedLines=3` for a one-line member, the surplus landing at the end
  of the file. The close brace is now taken as already on its own line when the **preceding token's**
  trailing trivia ends the line, which is where that newline lives after a mid-type insertion.
- **`changed_files` no longer replays a listing the watcher cannot invalidate.** The memo's freshness
  test was the watcher's own counters plus `.git/index`, `HEAD` and `packed-refs` - but
  `WorkspaceSync.Notice` and `Touched` discard every path under `bin`, `obj`, `artifacts`,
  `TestResults`, `node_modules`, `.vs`, `.idea` and `.claude` session state, and an untracked file is
  in no git index, so a file appearing or vanishing under one of those directories moved nothing the
  stamp reads. A repeat call then replayed the previous listing with `UNCHANGED` while the tree had
  moved under it - and that stale answer is the cheap unscoped call every end-of-task review opens
  with. `WorkspaceSync` now counts **every** watcher event as `Stirred` before any exclusion test,
  skipping only `.git` internals - whose churn the stamp already reads through `index` - and
  `GitStampAsync` folds that count into the stamp. Covered by
  `ChangedFiles_AfterAFileAppearsUnderAWatcherExcludedDirectory_DoesNotReplayTheStaleListing` and
  `IsGitPath_IsTrueOnlyForThePathsInsideTheGitDirectory`.
- **`edit_text edits=` lands occurrence 1 and occurrence 2 of one anchor in a single call.** Entries
  were applied in order against the text the previous one produced, so the second entry's ordinal no
  longer existed by the time it ran - and the batch was refused up front rather than mis-applied, which
  cost three calls for every repeated-anchor sweep across sibling declarations. Every entry's anchor is
  now resolved against the **original** text and the entries are applied by **descending offset**, so
  both land in one call; a batch whose anchors do not all resolve in the original text keeps the
  previous in-order behaviour and its per-entry errors. Two entries whose ordinals **normalize to the
  same occurrence** are still refused before anything is written - descending order cannot separate
  them, and applying both would silently rewrite an occurrence nobody addressed. That refusal now also
  covers `occurrence=0` beside `occurrence=1` and two `occurrence=0` entries, which resolve to the same
  match and previously either half-applied or, when the replacement re-introduced the anchor, landed
  twice and reported `edits=2/2`. The `section=` case is unchanged, because adding or dropping a
  heading really does move the ordinals under it. Covered by
  `TwoBatchEntriesAnchoringOnOneAnchorWithDifferentOccurrences_BothLandInOneCall` and
  `TwoBatchEntriesNamingOneFileTwoWays_AreOneWriteAndShareTheOriginalOrdinals`,
  `TwoBatchEntriesNamingTheSameOccurrenceOfOneAnchor_AreStillRefusedBeforeAnythingIsWritten` and
  `TwoBatchEntriesWhoseOrdinalsNormalizeToTheSameOccurrence_AreRefusedBeforeAnythingIsWritten`.
- **`find_files` tells an absent path apart from an excluded one.** A zero-result listing said only
  `no file matched`, so a file the workspace walk refuses to hold - anything under `bin`, `obj`,
  `artifacts`, `TestResults`, `node_modules`, `.vs`, `.idea` or `.claude` session state - was
  indistinguishable from one that is not on disk, and the only way to tell them apart was a
  `powershell Test-Path` fallback. A listing of zero whose pattern is a **concrete path** now probes the
  disk and answers `ABSENT`, `EXCLUDED` naming the directory rule that skips it, `OUTSIDE` when the
  path resolves outside the workspace root - which is never probed - or `EXISTS`, and an `EXISTS`
  names the `name=` or `tracked=` filter that dropped it rather than guessing a cause it cannot prove.
  A real glob keeps the previous note. `Errors.DocumentNotFound` points at that verdict.
  Covered by `FindFiles_ForAConcretePath_TellsAbsentApartFromExcluded` and
  `ExcludedBy_NamesTheRuleThatSkipsThePathAndNothingForAWalkedOne`.
- **`diff_symbols` folds a non-C# file onto one record.** Every hunk of a file the tool cannot map got
  its own `path:start-end  HEURISTIC  not a C# document in this workspace` line - a line range that
  addresses nothing, repeated once per hunk, measured at ~15 % of a mixed change set's response. Those
  hunks now answer one record per file, `SKILL.md  12 hunks  HEURISTIC  not a C# document in this
  workspace`, and the `diff_text path=` steer still names every such path. Covered by
  `DiffSymbols_ForANonCSharpFile_FoldsEveryHunkOntoOneRecord`.
- **`read_text headings=true` bounds a deep heading map.** `CHANGELOG.md` answered 240 section lines -
  about 3 000 tokens - to locate one heading, which costs more than reading the section would. A map
  over 40 sections now folds to the deepest heading level that fits, never shallower than `##`, and
  says `maxLevel=2 applied - N deeper section(s) hidden`; `maxLevel=` still narrows explicitly and
  `verbose=true` restores every level. A file whose folded level would answer a single heading is left
  unfolded, so a document written entirely in `###` is never reduced to nothing. Covered by
  `ReadText_WithHeadings_FoldsADeepMapToTheLevelsThatFitAndSaysWhatItHid`.
- **`replace_symbol_body` takes `declaration=` as an alias for `body=`.** That is the parameter name
  `replace_symbol` and `add_member` both take, so the obvious guess cost a rejected call plus a re-sent
  body. Covered by `ReplaceSymbolBody_TakesDeclarationAsAnAliasForBody`.
- **`get_symbol_source` reads a member at a git ref.** `read_text` and `get_file_outline` took `ref=`
  and this one did not, so "what did this member look like before the change" had to be a line range
  against a revision - and a clipped range rewrote a body from truncated text with the build, the
  analyzers and 389 tests all green on the corruption. `get_symbol_source(symbolId, path, ref)` now
  parses that revision's own text against the owning project's metadata references - so a full
  documentation id carrying a framework parameter type resolves - and returns the whole declaration;
  `path=` is required there, because a revision has no workspace index to search, and a batch is
  refused rather than partly answered. Covered by
  `GetSymbolSource_AtARef_AnswersThatRevisionsWholeDeclarationRatherThanALineRange` and
  `GetSymbolSource_AtARef_ResolvesAFullDocumentationIdCarryingAFrameworkParameterType`.
- **A relative `path` hint picks the workspace that actually holds the file.** `PathBoundary.Contains`
  resolves a relative path against the server's working directory, so with two workspaces loaded a hint
  naming a file under exactly one of them was undecidable and every call answered
  `ERROR AmbiguousWorkspace`. A relative hint that matched no root by prefix is now resolved against
  each loaded root and taken when the file exists under exactly one; nothing is guessed - zero or two
  still refuse. Covered by `Resolve_WithARelativePathHintThatExistsUnderOneRootOnly_PicksThatWorkspace`
  and `Resolve_WithARelativePathHintUnderNoRoot_StillRefusesRatherThanGuessing`.
- **The guard routes a replaced command to the tool that advertises it.** `git diff --stat` was sent to
  `diff_symbols` while `changed_files`'s own description opens `Replaces Bash git status and git diff
  --stat`; the `--stat`, `--numstat`, `--name-only` and `--name-status` family now routes to
  `changed_files` (`changed_files staged=true` under `--cached`/`--staged`). The new census
  `EveryToolThatAdvertisesItReplacesAShellCommand_IsWhereTheGuardRoutesIt` found two more of the same
  class and both are fixed: `dotnet test --list-tests` routes to `list_tests` instead of `run_tests`,
  and `dotnet list package` to `package_list` instead of falling through to `run_tests`. Also covered by
  `Guard_ForACountsOnlyDiff_RoutesToTheToolThatAdvertisesIt` and
  `Guard_ForAListingCommand_RoutesToTheListingToolRatherThanTheRunner`.
- **The stale-run annotation cannot be unwired.** `build` and `run_tests` wrapped their runner in one
  line inside `Replayable`, and substituting the raw runner for the wrapped one left every test green,
  because the only E2E assertion was the *absence* of a marker. `Replayable` now takes a `WatchedRun`,
  whose only execution path snapshots `EditPulse`, runs and annotates - there is no unwrapped runner in
  scope to substitute - and the snapshot is proven in both directions by a deterministic unit test whose
  own run delegate writes while it is in flight. Covered by
  `InvokeAsync_WhenADocumentChangesWhileTheRunIsInFlight_AnnotatesTheVerdictStale` and
  `InvokeAsync_NeverReplacesTheVerdictItWraps`; `StaleRun`'s own two directions stay covered by
  `StaleRunTests`, which needs no process-global counter to do it.
- **`edit_text` names a batch's size limit before its anchor collisions.** A batch that is both over
  the 25-entry cap (or the 10-per-file cap) and carries repeated anchors was answered with the
  collision, which is the less actionable of the two - the caps are hard limits and the collision is
  fixable by an argument. `Grouped` and both caps now run first; nothing is written before the
  collision check either way, because grouping only reads.
- **The four surface-cost ratchets are raised by a measured, stated amount.** `ref=` on
  `get_symbol_source` and `declaration=` on `replace_symbol_body` are two new optional parameters, and
  a parameter costs its name, its description and its schema frame in **every** `tools/list`. After
  trimming the new description text as far as it can go without losing the contract, the whole surface
  measures 30 816 tokens against a 30 700 budget, `SKILL.md` 25 095 against 25 000, the markup-narrowed
  surface 25 581 against 25 450 and the settings-narrowed surface 26 342 against 26 250. The budgets move
  to 30 900 / 25 200 / 25 700 / 26 450 - the measured cost plus a small margin, not a round number
  chosen to fit. Both parameters clear this repo's own bar of 32 calls per 500 sessions by a wide
  margin: `ref=` closes a defect class that shipped a silent body corruption past a green build, green
  analyzers and 389 passing tests, and `declaration=` removes a rejected call plus a re-sent body every
  time the name `replace_symbol` and `add_member` use is guessed here.

## [0.61.0] - 2026-09-16

### Added

- **`cleanup fix=ci` applies BOTH CI rule sets in one pass and answers one verdict.** This project's
  `CLAUDE.md` mandates `cleanup verify=true fix=style` and `cleanup verify=true fix=analyzers`
  back-to-back, so they were always two calls and two model gaps on every end-of-task gate. `fix=ci`
  runs the IDE fixers and then the CA fixers over the same document set, never runs the Roslyn
  whitespace formatter CI does not run, and tags every file a `verify=true` run names with the rule
  set that would change it - `style`, `analyzers` or `style+analyzers` - so the verdict says which CI
  command would be red. Covered by
  `FormatCleanE2ETests.Cleanup_WithFixCi_TagsEachFileWithTheCiRuleSetsThatWouldChangeItAndNeverTheFormatter`,
  `FormatCleanE2ETests.Cleanup_WithFixCi_AppliesTheIdeAndTheAnalyzerCodeFixInOnePass` and
  `FormatCleanE2ETests.Cleanup_WithAnUnknownFixMode_NamesCiAmongTheModes`. Closes `I540`.
- **The guard routes a shell WRITE to `write_text`, not to a read tool.** `cat > Foo.cs <<'EOF'` was
  correctly denied, and then answered `Call this instead: get_file_outline path="Foo.cs"` - a read tool
  for what is plainly a write, so the one runnable thing the hook exists to hand you was wrong. A
  denied text command whose only path operand is its own write-redirect target now answers
  `write_text path="Foo.cs" force=true content="..."`, and says `WRITES` in its reason. A read that
  merely redirects its output (`cat Foo.cs > out.txt`, `> /dev/null`) is unchanged and still routes to
  the read tool. Covered by
  `ToolGuardTests.Inspect_ForAShellRedirectThatWritesACSharpFile_NamesWriteTextRatherThanAReadTool` and
  `ToolGuardTests.Inspect_ForAShellReadThatMerelyRedirectsItsOutput_StillNamesTheReadTool`.
  Closes `I541`.
- **`workspace_status verbose=true` names the WHOLE tool surface's cost beside the advertised one**
  as `advertised=78 tools 28567 tokens  surface=88 tools 30237 tokens`. The figure was already
  computed but printed as an unlabelled `of 88 tools 30237` with no unit and no test, so the number a
  whole-surface budget census asserts could not be read from a probe and was re-derived by running
  the census - measured at three E2E runs against one 3 s probe. Covered by
  `ToolProfileE2ETests.WorkspaceStatusVerbose_ReportsTheWholeSurfaceBesideTheNarrowedOne`
  and `InstallCommandE2ETests.Call_WorkspaceStatus_AnswersWhatTheAdvertisedSurfaceCostsWithoutAnMcpSession`.
  Closes `I543`.
- **`build`, `run_tests`, `rerun_failed` and `list_tests` say when the tree moved under them.** A
  whole-solution run was launched, code was then edited, and the verdict that arrived described a
  tree that no longer existed - twice in one session, about 19 minutes of wall clock abandoned. Every
  one of those tools now records how many documents this server had written when the run began and
  ends its verdict with `STALE n document(s) changed after this run started` when that count moved.
  A stale verdict is never memoized, so the next identical call really re-runs. Covered by
  `StaleRunTests.Note_WhenDocumentsChangedWhileTheRunWasInFlight_CountsThem`,
  `StaleRunTests.Note_WhenNothingWasWrittenWhileTheRunWasInFlight_IsNull`,
  `StaleRunTests.Annotated_WhenADocumentChanged_AppendsTheStaleLineBelowTheVerdict`,
  `StaleRunTests.Annotated_WhenNothingChanged_ReturnsTheVerdictUntouched` and
  `BuildWarningsE2ETests.Build_WithNothingWrittenWhileItRan_CarriesNoStaleMarker`. Closes `I542`.
- **`TERSE112 comments` - the code policy's first rule that is ON with no `.terse.json` at all.**
  Nothing stopped an agent writing comments into C#, so it did: over four weeks of transcripts the
  edit family emitted **26 273 comment lines into C#-shaped payloads - 38.7 per 1000 emitted lines,
  on 16.1% of those edits (2 053 of 12 750) across 190 sessions**. The compile gate accepts every one
  of them, no analyzer fires on a comment, and `format`/`cleanup` must not rewrite payload text - so
  the only place to catch it is the moment of the edit. Every mutation now answers
  `WARNING policy  TERSE112  <file>:<line>  <declaration>  N comment line(s) exceeds 0` when it
  INTRODUCES a `//` or `/* */`, and still lands: the default action is `warn`, not `reject`, because
  refusing edits by default in every workspace would be a breaking change to the edit contract.
  `///` XML doc comments are never flagged. `{"policy": {"enabled": false}}` turns it off - that
  form and not `{"policy": {"rules": {"comments": false}}}`, because declaring a `policy` section at
  all turns the other twelve rules ON at their defaults, eight of them `reject`. Inside a policy you
  already want, `"rules": {"comments": {"action": "reject"}}` makes it a refusal, and a `.terse.json`
  that could not be read leaves the ambient rule off rather than enforcing what it could not parse. Covered by
  `PolicyServiceTests.Inspect_ForAnOwnLineComment_ReportsIt`,
  `PolicyServiceTests.Inspect_ForABlockComment_CountsEveryLineItSpans`,
  `PolicyServiceTests.Inspect_ForAnXmlDocComment_ReportsNothing`,
  `PolicyServiceTests.Inspect_WithNoCheckedInPolicy_StillReportsCommentsAndNothingElse`,
  `PolicyServiceTests.Effective_ForACheckedInPolicyThatDisablesEverything_StaysOff`,
  `EditToolsE2ETests.AddMember_IntroducingAComment_WarnsWithNoCheckedInPolicyAtAll`,
  `EditToolsE2ETests.AddMember_WithNoComment_CarriesNoCommentPolicyWarning` and
  `EditToolsE2ETests.AddMember_IntroducingAnXmlDocComment_IsNotFlagged`. Closes `I550`.




### Changed

- **The shell-text rows are scoped to the tree, the way the git rows already were.** The guard is
  installed user-wide, so `tail -5 scan.out` on a temp file - no `.cs` anywhere - was denied purely
  because the working directory happened to be a .NET tree, and the whole compound command had to be
  re-issued. A text command that names no .NET source and whose every path operand resolves OUTSIDE
  the tree is now **allowed**; one naming .NET source, or with any operand inside the tree, is denied
  exactly as before. The unit test that encoded the old denial is replaced in the same change by
  `ToolGuardTests.Inspect_ForATextReadOfAPathOutsideTheTree_AllowsItInsteadOfDenyingWhatIsNotDotNetSource`;
  `ToolGuardTests.Inspect_ForATextReadOfAPathInsideTheTree_StillNamesItAsDotNetSource` and
  `ToolGuardTests.Inspect_ForAShellTextReadWhoseOperandIsInsideTheDotNetTree_StillDenies` hold the
  other direction. Closes `I549`.
- **A name is saturation-checked against its EXACT matches, not against the fuzzy candidate set.**
  `SymbolLookup.ByNameAsync` asked `SymbolSearch` for the leaf name - subsequence-ranked, so
  `ISymbolModel` also matched `ISymbolViewModel` and `IVwapSymbolViewModel` - refused at
  `found.Count > NameCap`, and never reached the exact-name filter on the next line. One exact match
  among 138 fuzzy candidates was therefore unresolvable, and qualifying the name narrowed nothing,
  because `SymbolReference.Matches` also sat after the cap. The exact-name filter and the qualifier
  filter now run FIRST: a name with exactly one exact match resolves however many fuzzy candidates
  exist, and `SaturatedName` is answered only when the EXACT set saturates, or when there is no exact
  match at all and the fuzzy set does. `ByContainerAsync` gets the same ordering, and the remedy no
  longer tells you to qualify a name that is already qualified - it names
  `symbolId="T:<fully qualified name>"` instead. The search window widens from 101 to 512 candidates
  so the exact set is really the exact set. `fixtures/FixtureSolution` gains `ExactSaturation.cs`,
  101 symbols named exactly `Saturate`, because the fixture could not previously fail an
  exact-saturation assertion. Covered by
  `NavigationToolsE2ETests.GetSymbolSource_ForANameWhoseOneExactMatchIsBuriedInFuzzyCandidates_ResolvesItInsteadOfRefusing`,
  `NavigationToolsE2ETests.GetSymbolSource_ForAnUnqualifiedNameThatSaturates_StillRefusesRatherThanGuessing`,
  `NavigationToolsE2ETests.GetSymbolSource_ForAQualifiedNameThatStillSaturates_TellsYouToPassTheDocumentationId`
  and the unchanged
  `NavigationToolsE2ETests.GetSymbolSource_QualifiedByATypeThatDeclaresNoSuchMember_BlamesTheQualifierNotTheName`.
  Closes `I547`.
- **`.claude/commands`, `.claude/agents`, `.claude/skills` and `.claude/hooks` are listed, searched
  and read again.** The whole directory was excluded from the
  workspace walk, so a repo's own checked-in project commands and agent definitions - tracked by git,
  edited as often as a `.cs` file - could not be found at all: `find_files glob=".claude/**/*.md"`
  answered `0 files` and the file had to be reached through an absolute `root=`, which defeats the
  workspace-relative contract. The exclusion now covers only the session state beneath `.claude` -
  `worktrees/` (whole copies of the tree), `todos/`, `shell-snapshots/`, every other unlisted
  subdirectory and the files directly in `.claude` - so the agent-worktree doubling the exclusion
  existed to prevent is still prevented, and a session rewriting `settings.local.json` still cannot
  bump the sync generation. The rule holds at any depth, so a `.claude` created by a session started
  in a subdirectory is excluded exactly as the root one is.
  `fixtures/FixtureSolution` gains a `.claude` tree holding both kinds. Covered by
  `FileToolsE2ETests.FindFiles_ForACheckedInClaudeCommand_ListsItWhileStillHidingTheSessionState`,
  `WorkspaceExclusionTests.IsExcluded_UnderClaude_KeepsTheAuthoredFilesAndDropsTheSessionState` and
  `WorkspaceExclusionTests.Traversable_UnderClaude_KeepsTheAuthoredSubtreesAndDropsTheSessionState`.
  Closes `I548`.

### Fixed

- **A `write_text` or `edit_text` that changes nothing answers `0 files changed`, writes nothing, and
  says so.** `write_text path=X ref=HEAD` on a file that already matched HEAD answered
  `1 files changed` above an EMPTY diff and `changedLines=0`, while `changed_files` reported the tree
  clean - a claim of a change that did not happen, and the file was rewritten anyway, moving its
  mtime for nothing. The non-gated write path now compares the text first: identical content skips
  the write and answers the same `no change - the result is identical to what is already there` note
  the compile-gated path has always used. The workspace apply path also takes the target file's own
  byte-order mark rather than whatever encoding the Roslyn document happened to carry, so a restore
  of a BOM-less file cannot acquire one. Covered by
  `FileToolsE2ETests.WriteText_RestoringAFileThatAlreadyMatchesTheRef_IsAByteIdenticalNoOpAndSaysSo`.
  Closes `I546`.
- **`add_member` formats the node it inserted, not the whole declaration around it.** The inserted
  member was added and then the ENTIRE containing type - or, with `path=`, the entire file - was
  handed to the Roslyn formatter, so on a file whose style the formatter disagrees with, a two-line
  insertion rewrote unrelated lines: measured on a 960-line file with no `.editorconfig` governing
  `csharp_space_after_cast`, a 2-line insert answered `changedLines=7` and respaced five casts across
  four untouched methods. Across four weeks of transcripts `add_member` exceeded its own insert bound
  on 19.7% of its bounded edits. The `Formatter.Annotation` now rides on the inserted members instead
  of on their container, so only their spans are formatted; `replace_symbol` and
  `replace_symbol_body` still annotate the declaration they replace, which is the declaration they
  are rewriting. Covered by
  `EditToolsE2ETests.AddMember_FormatsOnlyTheInsertedNode_SoUnrelatedLinesStayOutOfTheDiff` and
  `EditToolsE2ETests.AddMember_ToAFileWithANamespace_FormatsOnlyTheInsertedTypeAndNotTheWholeFile`,
  against a probe file each test writes and deletes, whose casts the formatter would respace. A
  checked-in formatter-dirty fixture cannot serve here: the first `format` call in the suite rewrites
  it and the test then passes vacuously, which is exactly what the first full run showed. Closes `I544`.
- **A `.csproj` write changes the lines it targets and nothing else.** `project_set_property`,
  `project_add_reference`, `project_remove_reference`, `package_add` and `package_remove` round-tripped
  the file through `XDocument.ToString()`, so removing ONE line re-indented the whole file, respaced
  every `<Tag/>` to `<Tag />`, deleted the blank lines between `ItemGroup`s, flipped LF to CRLF and
  appended a trailing newline - a 69-line diff for a 1-line change, on a 148-project solution. Worse,
  the reported `changedLines` was computed against the reparsed document, so the response claimed the
  1-line change the file did not get. The document is now parsed with `LoadOptions.PreserveWhitespace`
  and written with `SaveOptions.DisableFormatting`, the original's trailing bytes, line endings and
  empty-element spacing convention are carried through, a removed element takes its own leading
  whitespace with it, and a newly created `ItemGroup`/`PropertyGroup` is indented like its siblings.
  Covered by
  `ProjectToolsE2ETests.ProjectSetProperty_ChangesOnlyTheLineItTargets_LeavingEveryOtherLineByteIdentical`
  and `ProjectToolsE2ETests.PackageRemove_DeletesOnlyItsOwnLine_LeavingEveryOtherLineByteIdentical`,
  which compare every untouched line byte for byte. Closes `I545`.
- **A test no longer deletes a fixture directory it did not create.**
  `TruncationAndScopeE2ETests.FindFilesAndSearch_SkipANestedAgentWorktree` created
  `fixtures/FixtureSolution/.claude/worktrees/probe` and then removed the whole `.claude` tree in its
  `finally` - harmless while nothing else lived there, and destructive now that checked-in fixture
  content does. It removes only the directory it created.
- **A `gate` equality assertion no longer compares the once-per-load realization note.**
  `AnalysisToolsE2ETests.Gate_WithChangedTrue_AnswersTheSameVerdictBecauseItIsAlreadyScopedThatWay`
  compared two whole `gate` responses, and the FIRST of the pair may carry
  `compilations=realized in Nms (once per load, not per call)` while the second never can - so the
  test was red or green according to whether the workspace had realized its compilations before it
  ran. It went red on the macOS leg only, after this release's larger fixture moved that timing. The
  comparison now drops that one documented line and keeps every other line, so a real difference
  still fails it.
- **The single-project run-timeout test no longer races the runner either.** `I399` gave
  `fixtures/SelectionSolution` a `TerseStallBuild` target so the BATCH timeout test could not be
  decided by how fast the machine was; `TestToolsE2ETests.RunTests_ThatExceedsItsTimeout_SaysSoInsteadOfClaimingSuccess`
  was the same shape and was missed - it drove one project with `timeoutSeconds=1` and hoped the
  build would not finish inside the second. On the macOS leg of `818ce3b` it did finish, and the run
  answered `3 failures` where the test wanted `FAILED timed out after`. `fixtures/FixtureSolution`
  gains the same conditional stall target and the test passes the property, so the build phase cannot
  finish inside the budget on any runner.











## [0.60.0] - 2026-09-15

### Added

- `history remote=true`, beside `tags=true`, merges origin's tag list into the local one and tags
  every row `local=yes|no remote=yes|no` - so "was this version ever pushed?" is one call instead of
  a `git ls-remote --tags` shell-out plus a by-eye diff of two listings. Passed on its own it is
  refused rather than ignored, because there is nothing to merge it into. `ToolGuard` now denies
  `git ls-remote --tags` (with or without `--refs`, with or without the `origin` operand) and routes
  it to `history tags=true remote=true`; `--heads`, another remote and a bare `git ls-remote` stay
  allowed, because nothing here answers them. Covered by `GitToolsTests`,
  `ToolGuardTests.Inspect_ForARemoteTagListing_NamesHistoryRemoteTags`,
  `ToolGuardTests.Inspect_ForARemoteListingHistoryCannotAnswer_LeavesItAlone` and
  `GitToolsE2ETests.History_WithRemoteButNoTags_IsRefusedInsteadOfIgnoringIt`.
- `add_member` takes `before=`, `after=` and `position=first|afterFields|last`, so a member is
  **placed** rather than appended. The only positioned alternative was `replace_symbol` on a
  neighbouring member, which re-sends a whole unrelated declaration to place four lines and carries
  the attribute-drop trap with it. Anchors resolve inside the target type by short name or
  documentation id; an anchor the type does not declare, two anchors together, an anchor beside a
  slot, and any placement beside `path=` are each refused naming what went wrong rather than silently
  ignored. The placement is not held by a `retryWith` token, exactly as `add=` and `rename=` are not.
  Covered by `EditToolsE2ETests.AddMember_WithAnAnchorOrASlot_PlacesTheMemberThereInsteadOfAppending`,
  `EditToolsE2ETests.AddMember_WithBothBeforeAndAfter_IsRefusedRatherThanPickingOne`,
  `EditToolsE2ETests.AddMember_WithAnAnchorBesideASlot_IsRefusedRatherThanIgnoringOne`,
  `EditToolsE2ETests.AddMember_WithASlotItDoesNotDeclare_NamesTheThreeItDoes`,
  `EditToolsE2ETests.AddMember_WithAnAnchorTheTypeDoesNotDeclare_NamesTheMembersItDoes` and
  `EditToolsE2ETests.AddMember_WithAPlacementBesideAPath_IsRefusedRatherThanDroppingThePlacement`.

### Fixed

- `add_member` and `replace_symbol add=` no longer append **into** a trailing `#region`. A closing
  `#endregion` lives in the type's close-brace leading trivia, so every appended member landed inside
  the last region of the file - new constants filed under "Nested types", invisible to the build, to
  `analyze` and to the suite, and caught only in human review. The append point is now the last
  position outside every region the type leaves open. Covered by
  `EditToolsE2ETests.AddMember_ForATypeWhoseTailSitsInARegion_LandsAboveTheRegionInsteadOfInsideIt`.
- `run_tests` no longer reports `slowAssembly=` for a project that executed fewer than five tests.
  One test is all fixed cost - a server spawn plus a fixture build - so a healthy E2E suite was named
  pathological at 5-9 s "per test" on every scoped run of a session. Covered by
  `DotnetRunnerTests.Pathological_ForARunTooSmallForItsFixedCostToAverageOut_SaysNothing` and
  `DotnetRunnerTests.Pathological_ForTheSmallestRunItStillRates_NamesTheAssemblyAndItsRate`.
- `BacklogClosureE2ETests.GetDiagnostics_WithTheSeverityAlias_AcceptsItAndAnswersAsMinSeverityDoes`
  compared two `get_diagnostics` responses for equality while **inheriting** a realized compilation
  from whichever test happened to run before it. When it was the first semantic call after a load,
  the aliased call carried the one-off `compilations=realized in Nms` line and the canonical one did
  not, so the assertion failed - on the macOS leg only, because within-collection ordering differs
  per runner and the tests added in this release shifted it. It now realizes the compilations itself
  before the two compared calls, which is this repository's own standing rule: make the test produce
  the state it asserts on, never inherit it. The assertion itself is unchanged.


### Changed

- Review-round corrections to the four rows above, each found by the fresh-context reviewer and each
  with the test that would have caught it:
  - `before=`/`after=` could not parse a **documentation id**, the half of the contract the outlines
    print for generic methods and members of generic types, which have no addressable short name. The
    anchor name is now cut at the first of `(`, `<`, `` ` `` or `~`, so `M:Ns.Type.Member~ReturnType`
    resolves instead of matching the return type's last segment - which could also anchor on the
    wrong member silently. Covered by
    `EditToolsE2ETests.AddMember_WithADocumentationIdAsTheAnchor_PlacesItInsteadOfRefusingIt`.
  - an anchor naming two overloads resolved to the first instead of refusing, which is the
    `AmbiguousSymbol` shape this server refuses everywhere else. It now refuses - and the anchor is
    matched on the **whole signature first**, falling back to the bare name only when no member
    matches exactly, so `before="Weigh(Boxed<IHandler>)"` picks that overload where `before="Weigh"`
    cannot. The refusal lists every overload's signature and says to pass one verbatim, which is
    provably the spelling the exact pass accepts; the first attempt at this shipped a remedy naming
    two actions that both re-refused, and the test now feeds the refusal's own text back in. Covered
    by `EditToolsE2ETests.AddMember_WithAnAnchorThatNamesTwoOverloads_RefusesAndNamesSpellingsThatPlaceIt`.
  - `history tags=true remote=true` appended the remote-only rows **last**, so the default
    `maxResults=50` dropped exactly the rows the call exists to surface - measured on this repository,
    which has 67 tags. They now come first.  Covered by
    `GitToolsTests.MergedTags_ForATagOnlyTheRemoteHas_ListsItBeforeEveryLocalRowSoTheCapCannotDropIt`.
  - `git ls-remote --tags --heads origin` was denied although `history` answers only the tag half,
    against the rationale the guard itself prints. `--heads` beside `--tags` is now left alone.
    Covered by an added row in
    `ToolGuardTests.Inspect_ForARemoteListingHistoryCannotAnswer_LeavesItAlone`.
  - the five-test floor was applied **after** `MaxBy(Rate)` picked the worst project, so one
    one-test project suppressed the `slowAssembly=` line for a genuinely pathological one. The floor
    now filters before the pick. Covered by
    `DotnetRunnerTests.Pathological_WhenTheHighestRateProjectIsTooSmallToRate_StillNamesTheProjectThatQualifies`.
  - `--refs` was dropped from the `ls-remote` arguments so an annotated tag's remote row carries the
    **commit** sha its local row prints, not the tag object's; the peeled `^{}` line the parser
    already deduped is what supplies it. A refusal now declares `showing N of M` candidates, git's
    read-only invocations run with `GIT_TERMINAL_PROMPT=0` so a credential helper cannot block to the
    60 s deadline, and a zero-length sha line is skipped rather than recorded.


- The three advertised-surface token ceilings were re-based on the measured cost of the four new
  optional parameters - `add_member`'s `before=`/`after=`/`position=` and `history`'s `remote=` -
  whose JSON schema and descriptions are irreducible once the capability exists. The descriptions
  were trimmed by ~780 characters first, which recovered about 195 of the ~415 tokens; the residual
  is the schema itself. `TokenBudgetE2ETests.TheAdvertisedToolPayload_StaysWithinItsBudget` moves
  from 30 400 to 30 700 (measured 30 565 over 88 tools),
  `MarkupProfileE2ETests.ToolsList_OverASolutionWithNoMarkup_CostsMeasurablyLessThanTheWholeSurface`
  from 25 100 to 25 450 (measured 25 331 over 57), and
  `ToolSettingsE2ETests.ToolsList_WithASettingsFile_CostsMeasurablyLessThanTheWholeSurface` from
  25 900 to 26 250 (measured 26 109 over 64). `SKILL.md` stayed inside its existing 24 600-token
  budget after the trim, so `DocsCoverageE2ETests.TheShippedSkill_StaysWithinItsTokenBudget` is
  unchanged. The ceilings remain ratchets: they are still tight enough that a format regression
  reddens them.


## [0.59.0] - 2026-09-13

### Added

- `TERSE_UNCHANGED_TRACE=1` appends a `memo:` line to every `build`/`run_tests` response that did not replay, naming the memo decision - `first run of this key`, `stamp moved: remembered '…' current '…'`, `stamp unavailable: <workspace> watch=<state> gaps=<n>`, `not remembered - the verdict is not a single line` - so a memo that never primes diagnoses itself in one run (I532).
- `edit_text` `row=`/`rows=` moves now accept `edits=` entries naming OTHER files, so closing a backlog row and writing its changelog entry is one call instead of two. An entry with no path of its own, or one targeting a file the row move itself rewrites, is refused before anything is written (I533).
- A locked-output `holder` line now carries `age=` (how long the process has run) and `cmd=` (its command line from the assembly name on, workspace root stripped; Windows via WMI, Linux via `/proc`, absent elsewhere), so telling a live E2E run from a stranded fixture host no longer costs shell fallbacks — `LockHolders.Describe`/`Scanned`/`BuildTools.StillLocked` became `DescribeAsync`/`ScannedAsync`/`StillLockedAsync`, covered by `LockHolders_ForThisProcess_ReportsItsAgeAndItsCommandLineTail` (I521).
- `get_symbol_source` and `find_usages` end with an `explore_symbol symbolId="<id>"` steer, once per id, when a second navigation tool asks about a symbol another one already answered this session — the composite was measured at 7 calls in 683 sessions while the chains it collapses ran 1,922 adjacent pairs, so the steer rides on the answer instead of waiting to be remembered (`ExploreSteer`, covered by `ExploreSteerTests` and `FindUsages_AfterASourceReadOfTheSameSymbol_SteersToExploreSymbol`) (I520).

### Fixed

- `package_add` on a centrally-managed solution wrote the `<PackageVersion>` element into the first `<PropertyGroup>` of `Directory.Packages.props`, breaking central package management for every project (`NU1015` on the next build). It now lands in the `<ItemGroup>` that already holds a `<PackageVersion>`, or a new `<ItemGroup>` when none does - and an `<ItemGroup>` carrying a `Condition` is never chosen, so a per-TFM pinning group cannot swallow an unconditional version (I531).
- The `build`/`run_tests` `UNCHANGED` memo never primed when the first call raced the asynchronous `--workspace` preload: its stamp was captured over zero loaded workspaces, so the repeat's stamp never matched and every repeat re-ran. The stamp is now computed after the preload settles (I532).
- A leading redirect no longer defeats the guard: `> out.log dotnet build X` tokenized with head `>` and was allowed whole. `Tokenized` now skips a prefix redirect operator and its target, so the segment classifies by its real command word and a replaced command behind one is denied - `>f`, `>>`, `2>`, `10>`, `&>`, `<`, `<<` and `<<<` shapes included (I534).
- The `build`/`run_tests` `UNCHANGED` memo could replay a green verdict against changed disk: an external edit the watcher had delivered but not yet absorbed left the generation counters unmoved, and the replay path never drains, so the stale answer repeated until some other call synced. The stamp is now computed after draining every loaded workspace's pending queue, and the `changed_files` listing memo drains the same way - its git-tool path never syncs, so a delivered-but-unabsorbed event used to hold `pending>0` and silently disable that memo for as long as no semantic call ran (I535).
- `read_text ranges=[...]` on a markdown file over 8,000 characters was silently discarded — the section map answered and the steer told the caller to "pass a line range", the very thing they had passed; `ranges=` now joins `verbose=`, `startLine=`/`endLine=`, `tail=`, `section=` and `columns=` in opting back into the text, on the `.cs` outline interception too (`ReadText_WithRangesOnALargeMarkdownFile_AnswersTheRangesNotTheSectionMap`) (I530).
- `SKILL.md` shed ~6,200 tokens (30,245 → 24,040 measured with `read_text tokens=true`): the per-job surface table now carries the job-to-tool mapping only — what each tool returns and its parameters stay in the advertised `[Description]`s every session already pays for — and `DocsCoverageE2ETests.TheShippedSkill_StaysWithinItsTokenBudget` is ratcheted from 30,300 to 24,600 so the file cannot grow back silently (I529).
- A byte-identical `changed_files` repeat with no watcher event and no git state change since (watcher generations plus the mtimes of `.git/index`, `HEAD`, `packed-refs` and the current branch ref) replays the previous listing with an `UNCHANGED` marker instead of re-shelling to git — 112 of 424 weekly calls (26%) were such repeats; the stamp also counts every watcher event (`WorkspaceSync.Events`), so an in-place edit to a file no index classifies (`.md`, `.txt`, `.json`) still invalidates it, and a watcher that is Off, Degraded, lossy or backlogged never memoizes (`ListingMemo`, `ListingMemoTests`, `ChangedFiles_RepeatedWithNoEventInBetween_ReplaysTheListingAsUnchanged`) (I528).
- A clipped `diff_text` is labelled `INCOMPLETE` and gains a real continuation: new optional `skipLines=` skips the first N diff lines, so the rest never re-pays the prefix, and the truncation hint names `skipLines=<next>` instead of steering to a wider `maxLines=` — 88% of real calls truncated and 83% of the truncated were read as whole (`DiffText_WhenClipped_LabelsItselfIncompleteAndContinuesWithSkipLines`) (I527).
- An UNSCOPED `analyze`, `format` or `cleanup` ends with a `next: gate` steer (`next: gate dryRun=true` under `verify`/`dryRun`), because 526 of 641 weekly calls to the three were the whole-solution end-of-task sweep `gate` collapses into one call while `gate` itself was called 16 times (`AnalyzeFormatCleanup_Unscoped_EndBySteeringToGate`) (I526).
- `build` gained the `UNCHANGED` refusal `run_tests` already had: a byte-identical repeat of a build that answered `build ok`, with nothing written and no watcher event since, replays the verdict instead of building — 205 of 332 weekly `build` calls (62%) were such repeats — with the same `force=true` opt-out (`UnchangedRun` now renders per tool; `Build_RepeatedWithNothingWrittenInBetween_AnswersUnchangedInsteadOfBuildingAgain`, `UnchangedRunTests`) (I525).
- A plain redirect (`>`, `>>`, `2>`, `<`) no longer forces a whole-command guard refusal: it binds to the pipeline it follows, so a batch carrying one is stripped-and-run like every other sound shape — heredocs, target-less redirects and `>&-` still deny whole. Measured: 94 of 179 weekly `NO part of the command ran` denials were a bare redirect (`ToolGuard.Redirections`, pinned by `Guard_ForABatchWithAPlainRedirect_StripsTheReplacedPipelinesAndRunsTheRest`) (I524).
- The I507 case-sensitivity fix in `FileTools.Grouped` and `FileTools.TrackedAsync` is now locked by tests that derive their expectation from the filesystem itself: `FindFiles_Tracked_IsCaseSensitiveExactlyWhereTheFilesystemIs` and `EditText_BatchGroupsPathsExactlyAsTheFilesystemDoes` create a case-only twin where the filesystem allows one, so reverting either comparer reddens the case-sensitive CI leg (I523).
- A truncated `read_text section=` read reported the whole FILE's line count as its total (`40/5603 lines truncated`, `next: startLine=49 (total=5603)` for a ~90-line section); both now count against the section's own span, pinned by `ReadText_WithASectionThatIsTruncated_ReportsTheSectionsOwnSpanNotTheFiles` (I522).
- The three token-ceiling claims in `README.md` and `NUGET_README.md` (`29,800-token ceiling`, `57 tools, ≤24,600 tokens`, `64 tools, ≤25,400 tokens`) were asserted by no test; they now read 30,400 / 25,100 / 25,900 — the ceilings `TokenBudgetE2ETests`, `MarkupProfileE2ETests` and `ToolSettingsE2ETests` actually assert — and `DocsCoverageE2ETests.EveryTokenCeilingTheDocsClaim_IsAssertedByATest` discovers every `≤N tokens` / `N-token ceiling` claim from the doc text and fails when no test under `tests/` names its number (I517).
- `terse serve --help` described `--tools` as defaulting to `core` with unrecognised values falling back to `core`, while `ToolProfile.Resolve` has always defaulted to the families the loaded solution holds; the option text now lives in `ToolProfile.ToolsOptionDescription`, says so, and `ToolProfileTests.ToolsOptionDescription_NamesTheDefaultResolveReturns` asserts the help text against what `Resolve(null, null)` actually returns (I518).

## [0.58.0] - 2026-09-12

### Added

- `read_text ranges=["42", "101-102"]` reads several **discontinuous** line ranges of one file in a
  single call, at most 20 entries, each either a line or a range, 1-based. The existing gutter already
  prints a number only where the numbering jumps, so the answer reads as one file rather than as a
  concatenation. It is refused beside `startLine`, `endLine`, `tail`, `headings`, `section` and
  `columns`, a malformed entry is named back, and a read whose every entry sits past the end of the
  file says so instead of answering empty. Locked by
  `ReadText_WithSeveralRanges_ReturnsOnlyThoseLinesAndNumbersOnlyTheJumps` and
  `ReadText_WithAnEmptyRangesArray_AnswersExactlyWhatNoRangesWouldAnswer`. Closes `I501`.

- `replace_symbol append=true` beside a `retryWith` token ADDS the `symbolIds=`/`declarations=` pairs
  you pass to the batch the token holds, instead of correcting it - the way the callers a `CS7036`
  rollback names land beside the member that broke them without re-sending the held declarations. A
  bare `symbolIds=` beside a token still overrides, which is how a mis-typed id is corrected, and
  `append` without a token is refused naming it. Closes `I502`.
- `replace_symbol fix=["add:1=<corrected>"]` corrects a held `add=` helper on a `retryWith` replay,
  in the same 0-based scheme `fix=["1=<corrected>"]` already uses for held declarations, so one
  malformed helper no longer costs the whole `add=` array. An index the token does not carry is
  refused naming the range and saying which of the two arrays it counted. Closes `I503`.

- `workspace_status verbose=true` now ranks the ten tools whose **parameter** descriptions cost most,
  as `parameterDescriptions, costliest first: replace_symbol=958 edit_text=839 ...`, so the largest
  single component of the advertised surface is attributable per tool instead of only in total.
  Measured at this commit: the ten worst hold **5 671 of 11 318** parameter-description tokens - half
  the cost in ten of 78 advertised tools. Closes `I504`.

- `cleanup paths=[...]` takes up to 10 files, directories or globs in one pass, exactly as `analyze`
  and `format` already did. It was the single most-refused parameter of any tool in the measured week
  - 30 `InvalidArgument` rejections - and its absence also meant no `cleanup` response could carry the
  consecutive-call batching steer, because the tool declared no plural parameter to name. Locked by
  `Cleanup_WithAPathsEntryThatMatchesNothing_IsScopedToItRatherThanTheWholeSolution`. Closes `I509`.

- The guard's sleep row now covers a PowerShell-hosted wait - `powershell -Command "Start-Sleep
  -Seconds 900"` - which the bash-only row could not see because the command word is the host, not the
  sleep. The loop carve-out is applied to the hosted text too, so a `while` loop that pauses inside it
  is still allowed. Measured: 126 `Start-Sleep`-bearing calls, 117 of them unguarded, 0.90 h of wall
  clock in one week, against 6 bare bash sleeps. Closes `I510`.
- The guard stands down on `TaskOutput` and `TaskList` - it ALLOWS the call and attaches the measured
  cost of polling for a result the harness already delivers: 272 calls, 22.5 h and 29.7% of all tool
  wall time in one week, p90 and p99 both at the 600 s ceiling. It is deliberately not a denial: 207
  of those 272 followed a real completion notification and are legitimate status reads. The hook emits
  it as `hookSpecificOutput.additionalContext` with no `permissionDecision`, so the call is never
  auto-approved and the normal permission flow is untouched. Locked by
  `Render_ForABackgroundPoll_CarriesTheStandDownReasonTheAgentActuallyReceives`, which asserts on the
  rendered hook output rather than the in-memory verdict. Closes `I511`.

- `delete_symbol allowErrors=true` applies a delete the compile gate would roll back, the way every
  other edit tool already took it. It was the most-guessed missing parameter of any edit tool: 19 of
  101 `delete_symbol` calls were rejected in the measured week - the highest rate of any writer - and
  11 of those 19 named `allowErrors`. Part of `I512`.
- A rejected parameter name now names the accepted one it meant - `; did you mean find -> oldText?` -
  from a curated synonym table plus a both-ways prefix match. It costs **zero** schema tokens, which
  is why it was chosen over adding alias parameters: `I504` measured parameter descriptions as the
  largest single component of the advertised surface, and six aliases would have been paid on every
  request forever to fix half as many calls. Closes `I516`.


### Changed

- The consecutive-call batching steer now names the PER-ENTRY shape for the two tools whose entries
  are objects rather than identifiers: `edit_text` gets `each entry is {path, oldText, newText} and
  may carry its OWN path, so a run across DIFFERENT files is one call`, and `write_text` the same for
  `{path, content}`. 439 of the 496 `edit_text` calls that sat in runs crossed different paths, which
  `edits=` has always served - the steer just never said so. Closes `I513`.
- An edit that introduces an info-severity compiler diagnostic now names the exact next call -
  `analyze changed=true severity=info` - instead of only saying analyzers are not run at the write.
  254 of 271 `analyze` calls in the measured week were whole-solution. Part of `I514`.
- `CLAUDE.md` and `SKILL.md` no longer state that 48% of `run_tests` calls and 75% of `build` calls
  are byte-identical repeats. Re-measured with an instrument that also asks whether anything was
  WRITTEN between the two identical calls, the provably-redundant share is 6.1% and 10.0%. Closes
  `I515`.

- `find_files`' depth-fold steer now costs **one** pass over the listing per candidate depth instead
  of two. The row count is derived from the prefix map itself - files with no prefix, plus the number
  of distinct prefixes - which is exactly what the old `Singles` plus `Multiples` pair computed by
  walking the file list a second time. The per-depth early exit is unchanged, so the common case
  halves from two walks to one and the worst case from eight to four. Closes `I506`.
- `rename_symbol` stops scanning changed documents once it has collected the unrewritten occurrences
  it will list, instead of materializing every remaining document's whole text to discard it. Part of
  `I505`.


- `README.md` and `NUGET_README.md` rewritten from scratch around the five reasons the server is
  installed - token saving, speed, code quality, control over what the agent may emit, and the stack
  it reaches (Blazor/Razor, XAML for MAUI/WPF/WinUI/Avalonia, ASP.NET Core Minimal APIs and DI, `.resx`
  localization). Every measured number is carried over unchanged; what changed is the structure: a
  five-row pitch table at the top, one section per reason with the sample output that proves it, an
  anchor nav, and the install and 88-tool sections moved below the pitch. `list_endpoints` now documents
  the Blazor `@page` routes it has always returned, and `gate` is shown with the four steps it really
  runs - analyze at info severity, format, cleanup fix=all, analyze again - and its `dryRun=true` verify
  mode. Three token-budget figures the old files carried are corrected against the assertions that back
  them: the markup-narrowed ceiling is 24 600 (`MarkupProfileE2ETests`), the settings-narrowed one
  25 400 (`ToolSettingsE2ETests`) and the whole-surface one 29 800
  (`TokenBudgetE2ETests.AdvertisedPayloadBudget`).

### Fixed

- `edit_text edits=` keyed its per-file groups with `StringComparer.OrdinalIgnoreCase`, so on a
  case-sensitive filesystem two entries naming `a.md` and `A.md` collapsed into one group, both edits
  landed on whichever spelling arrived first, and the answer reported one changed file. It now keys
  with `PathBoundary.Comparer`, which is `Ordinal` on Linux and `OrdinalIgnoreCase` elsewhere. The
  same one-line defect in the `find_files tracked=true` path set is fixed with it. Closes `I507`.
- The guard's shell-text denial no longer claims a path OUTSIDE every workspace root is C#/.NET
  source. Reading a background task's output out of the OS temp directory from a repository working
  directory was denied with `is C#/.NET source`, which is false - the denial is the cwd rule. It now
  says so and names `read_text`, which takes an absolute path outside the workspace and tags it
  `outside-workspace`. A path inside the tree keeps the original reason. Closes `I508`.



## [0.57.0] - 2026-09-04

### Added

- **`edit_text edits=` entries take their own `force`**, exactly as they already take their own
  `path`. The top-level `force` stays the default for entries that omit it, so nothing an existing
  call means changes, and the docs-gate shape of this repository - one `.cs` attribute edit beside
  three markdown files - is one call instead of two. Measured motivation: a 5-entry batch across
  `DotnetRunner.cs`, `CHANGELOG.md`, `SKILL.md` and `IMPROVEMENTS-ARCHIVE.md` landed 4 entries and
  answered `REFUSED src/TerseSharp.Server/DotnetRunner.cs: InvalidArgument - is a C# file`, costing a
  second call and a ~6 s model gap. Locked by
  `EditText_WithAPerEntryForce_LandsACSharpEntryBesideAMarkdownOneInTheSameBatch` (I486).

- **`resx_set` takes `files=[{path, entries}, ...]`**, at most 10, writing a whole culture family in
  one call. `entries=` is same-file only, so a localization sweep across culture files could not be
  expressed by any parameter the tool declared: measured at 329 calls across 36 sessions with a
  longest unbroken run of 115 consecutive calls, 250 of whose responses had already named a batch
  parameter that could not answer them. An entry with no `entries`, an 11th entry, and a `files=`
  beside a top-level `key`, `value` or `entries` are each refused by name rather than dropped. Locked
  by `ResxSet_WithFiles_WritesAWholeCultureSweepInOneCall` and
  `ResxSet_WithFilesBesideATopLevelWriteOrABlankEntry_IsRefusedByIndexInsteadOfDroppingOne` (I496).
  The parameter costs **75 tokens of advertised surface**, which is the whole of this release's
  growth: `AdvertisedPayloadBudget` moves 29 700 -> 29 800 and the settings-narrowed budget
  25 250 -> 25 400, and every other description this release touched was trimmed back to at or below
  its previous length so the ceilings absorb the capability and nothing else. `SKILL.md` was cut by
  ~1 500 tokens over the same round to stay inside its unchanged 30 100 budget. **I504** is the open
  row that must give this back: `parameterDescriptions` is 11 578 tokens, 39% of the whole frame.

- **A wide `find_files` listing ends with the `depth=` that would fold it** -
  `next: depth=1 folds this to 2 rows` - computed from the paths already in hand, the way
  `changed_files` ends with the exact `diff_symbols` call. It rides only on an unfolded listing of 25
  files or more and only when some depth really halves the rows, so a listing with nothing to fold
  says nothing. Measured motivation: `find_files glob="src/**/*.cs"` answered 215 paths (~4 000
  tokens, ~3 500 of them never read) to locate the ~12 files ten backlog rows lived in, and neither
  `depth=` nor `name=` was reachable from that question. Locked by
  `FindFiles_WhenTheListingIsWide_EndsWithTheDepthThatWouldFoldIt` (I487).

- **An edit reports the info-severity compiler diagnostics it introduced** - `info=N introduced`, with
  `verbose=true` naming them. The tier is the compiler's own: the project's analyzers are not run on an
  edit, and the response says so rather than letting `info=` read as a claim about `CA`/`IDE` rules.
  Locked by `AnEditIntroducingAnInfoDiagnostic_CountsItInsteadOfAnsweringAsIfTheTierDidNotExist`
  (I492, I498, I499).

- **`rename_symbol` reports the comment and string-literal occurrences it did not rewrite** -
  `HEURISTIC  comment|string  <name>  NOT rewritten, a match inside a comment is not decidable`, up to
  ten, over every document the rename touched. Roslyn's `RenameInComments` and `RenameInStrings` stay
  off, because no compiler checks that text and the compile gate could not catch a wrong rewrite; the
  gap is now reported instead of silent. Locked by
  `RenameSymbol_WithTheOldNameLeftInACommentOrString_ReportsThemAsNotRewritten` (I493).

- **The `PreToolUse` guard records why it allowed a command it could have replaced** -
  `no-tool <driver subcommand>` when the tree is a .NET one and nothing here serves that command
  (`no-tool git commit`, `no-tool dotnet restore`), `cwd-not-dotnet` when the command is replaceable
  but the working directory is not a .NET tree, and nothing at all for a command no tool here
  replaces. The subcommand rides in the label so a scan can group the deliberate carve-outs apart
  from a genuine gap. It rides on the `GuardVerdict` and on the `TERSE_GUARD_LOG` entry, so the next scan
  can separate the leak classes instead of inferring them: one measured week recorded 463 leading
  shell text tools and 308 replaceable `git` subcommands against 252 denials of every kind. Locked by
  `Inspect_WhenItAllowsACommandItCouldHaveReplacedInADotNetTree_RecordsThatNoToolServesIt`,
  `Inspect_WhenItAllowsAReplaceableCommandOutsideADotNetTree_RecordsThatTheCwdWasNotRecognised`,
  `Inspect_ForACommandNothingCouldReplace_RecordsNoAllowanceAtAll` and
  `GuardLogEntry_ForAnAllowedReplaceableCommand_CarriesTheAllowanceSoAScanCanSeparateTheCases` (I495).

### Changed

- **An unfiltered outline of a type declaring more than 40 members answers its member COUNT instead
  of its members** - `45 members - contains= or all=true` - where it used to print the first 40 and
  count the rest. `contains=` and `all=true` open it, and a filtered outline is unchanged. This is a
  **response format change**: measured motivation is that the cap paid for a payload nobody asked for
  - `BuildTools.cs` answered `44 of 62 members` and `DotnetRunner.cs` `47 of 125 members`, together
  ~3 000 tokens, to locate 6 members, and `contains=` could not have been passed first because the
  member names were what the call was for. `get_type_outline` is deliberately **not** collapsed - the
  caller has already named the type there, so it keeps its 40-member cap - and the `symbolIds=[...]`
  batch line is suppressed whenever any type collapsed, so a partial batch is never offered. Locked by
  `GetFileOutline_OnAWideType_AnswersItsMemberCountInsteadOfItsMembers` and
  `GetTypeOutline_OnAWideType_StillListsItsMembersBecauseTheCallerAlreadyNamedIt` (I488).

- **The `razor_*` family is hidden from a workspace whose Razor source generator did not run**, not
  only from one that holds no `.razor`/`.cshtml` file. Those ten tools cannot resolve a component or a
  parameter in that state at all, and they cost roughly 3 400 tokens of advertised surface. This is an
  **advertised-surface change**: `workspace_status` now reads
  `tools=razor_* hidden - this workspace holds no such file, or cannot answer for the ones it holds`.
  Locked by `LoadingASecondWorkspaceThatHoldsMarkup_ReAdvertisesTheFamiliesItServes` and
  `WorkspaceStatus_NamesEveryFamilyTheWorkspaceCannotServe` (I497).

- **A refusal naming an unrecognized parameter ends with the running version** -
  `running terse=0.56.0 - a parameter absent from that set is version drift, not a typo`. The shipped
  `SKILL.md` describes the binary it shipped with, and the connected server is whatever
  `dotnet tool install/update` last put on PATH; when they differ the refusal is now legible as drift
  rather than as a typo. `InvalidArgument` was the only error code a measured 246-transcript week
  produced, 242 times. Locked by
  `ATool_RefusingAnUnrecognizedParameter_NamesTheRunningVersionSoSkillDriftIsLegible` (I485).

- **When a locked build names no holding process, the holders are found in-server** by scanning this
  machine for processes that map a file of this tree, tagged `HEURISTIC` and classified with the
  wording `LockHolders` already produces, instead of the note telling the agent to list them itself.
  Measured motivation: that instruction produced 2 `Bash` PowerShell calls and ~2 000 tokens of
  process table. When nothing maps the tree the note says that too, which points at an editor or a
  file browser over the output directory. Locked by
  `LockHolders_Scanned_FindsTheProcessesMappingThisTreeAndAnswersNothingOutsideIt` and
  `StillLocked_WithNoNamedHolder_ScansForThemInServerInsteadOfDelegatingToAShell` (I489).

- **The duplicate-anchor refusal now reads `address the same oldText`** rather than `anchor on the
  same oldText`, because it also covers `section=`-addressed entries, where it reads
  `address the same section heading` and carries its own remedy (I491).

- **`SKILL.md`**: the polling half of the sleep gate (reading `TaskOutput`/`TaskList` to obtain a
  result the harness delivers by itself is the same breach as `sleep N` - 14.08 h and 13.0% of all
  tool wall time in one measured week), the input side of the batching rule (20.8 M characters sent,
  14.19 M of them by the four writers, ~19% of all tool output tokens), and a line separating what
  terse can decide (analyzer-owned allocation and blocking calls) from what it cannot (host-conditional
  `ConfigureAwait`) (I494, I500, I499).

### Fixed

- **`edit_text edits=` compares entry paths by file identity, not by the spelling passed.** Two
  entries naming `docs/Foo.md` and its absolute path were neither grouped into one write nor
  collision-checked, so the file was opened, written, then re-opened by the second group - which read
  the post-write text, making an `occurrence=` address something other than what the caller counted.
  Both the grouping key and the duplicate-anchor comparison now resolve each path once. Locked by
  `TwoBatchEntriesNamingOneFileTwoWays_AreOneWriteAndAreCollisionChecked` (I490).

- **`edit_text edits=` duplicate detection covers `section=` entries.** The check returned early when
  an entry carried no `oldText`, so two `section="### Added"` entries with `occurrence=1` and
  `occurrence=2` bypassed it entirely. They are now refused when the first entry adds or drops a
  heading, which is what moves the ordinals; two `place=append` writes into different occurrences of
  one heading stay legal, because they cannot. Headings are counted by `DocumentOutline.Headings` -
  the same fence-aware, column-0 parser that resolves `occurrence=` - so a `#` inside a fenced code
  block neither hides a real renumber nor invents one. Locked by
  `TwoBatchEntriesAddressingOneSectionHeading_AreRefusedOnlyWhenTheFirstMovesTheOrdinals` and
  `TwoBatchEntriesAddressingOneSectionHeading_CountHeadingsTheWayTheSectionEngineDoes` (I491).

## [0.56.0] - 2026-08-30

### Added

- **`replace_symbol` takes `fix=["<index>=<corrected declaration>"]`**, which corrects individual
  held declarations on a `retryWith` replay instead of re-sending the batch. The index is the entry's
  0-based position in the `declarations=` array the token holds, every held entry `fix` does not name is
  replayed unchanged, and an index the held batch does not carry is refused naming the range it could
  have used. `fix` without `retryWith` is refused rather than ignored, and a malformed entry is named
  by its own position. The rejection note now names the parameter, so it is discoverable from the
  failure that needs it. `InvalidArgument` joins the holdable rejection codes, so a batch refused for
  a syntax defect in one declaration also mints a token. Measured motivation: a 5-declaration batch
  rejected twice for two one-line defects cost ~9 400 characters to re-send; the same two retries now
  cost the token plus the two corrected declarations. Locked by
  `ARetryCarryingFix_ReplacesOnlyTheHeldDeclarationItNamesAndReplaysTheRest` (I475).

- **`read_text` takes `cellChars=N` beside `columns=`**, capping each projected cell and clipping the
  rest with a trailing ellipsis. The response says once how many cells it clipped
  (`cellChars=60 clipped 14 of 32 projected cell(s)`), so the omission is never silent, and the cap
  applies before the `maxChars` budget so a clipped projection fits more rows. `cellChars` without
  `columns=` is refused naming `maxChars=`, and a value below 8 is refused naming the floor. Measured
  motivation: the `Finding` column of this repo's own open backlog is prose - 10 rows totalling ~7 000
  characters - when the question that projection is used for is almost always "which ids are open",
  which `cellChars=60` answers in ~600. Locked by
  `ReadText_WithCellChars_ClipsEveryProjectedCellAndCountsWhatItClipped` (I476).

- **`read_text stamp=true` returns the file's last-write time**, and `edit_text` and `write_text` take
  `ifUnchangedSince=` to refuse a write whose file moved since that stamp. The stamp is round-trip UTC
  (`stamp=2026-08-29T18:04:11.1234567Z`), rides on every shape `read_text` returns and once per
  `paths=` entry, and answers `UNRESOLVED` under `ref=`, which reads a revision rather than a file.
  The refusal is `ERROR EditConflict` naming the path, the time on disk and the time you passed, and
  it happens before anything is written - including on a `write_text ref=` restore. It carries ONE
  file's stamp, so a call that writes more than one file - `edits=` across two paths, `files=`, a
  `section=`/`row=` move into a `toPath=` - is refused rather than checked against a file the stamp
  was not taken from, which would be a refusal the tool cannot prove. A value that is not a
  round-trip UTC timestamp, or one carrying no zone (which would silently be read as local time and
  could let a racing write land), is refused by name. Measured motivation: a concurrent session on this shared tree rewrote a file between the read
  and the write, silently reverting a 15-row change set. Locked by
  `IfUnchangedSince_RefusesAWriteWhoseFileMovedAndLetsOneThroughWhoseFileDidNot` (I478).

- **`run_tests` and `rerun_failed` name an assembly that is pathologically slow FOR ITS OWN SIZE.**
  When the worst assembly's mean cost crosses 5 000 ms per test the verdict line gains
  ` slowAssembly=<name> <n>ms/test - pass slowest=10 to see which`, computed from the `durationMs`
  and test count the run already reports - the same shape as the existing `concurrency=Nx` line, and
  the same opt-in discipline, because `slowest=` itself stays off by default. A single-project run
  that reports no per-project summary is named from the target. Measured motivation: an
  `ArchitectureTests` assembly ran 494 tests at 17.4 s of CPU each - a 31x wall-clock regression that
  sat in a repo for weeks with every gate green, and that `slowest` had to be asked for by name to
  see. Locked by `Pathological_ForAnAssemblyWhoseMeanTestCostsSeconds_NamesItAndItsRate` and
  `Pathological_ForASuiteWhoseMeanTestIsOrdinary_SaysNothing` (I482).

### Fixed

- **`edit_text edits=` refuses two entries of one file that anchor on the same `oldText` and carry
  `occurrence=`, before anything is written - and before the first FILE of a multi-file batch is
  written**, naming both by the caller's own index and stating why: entries are
  applied in order against the text the previous one produced, so once `occurrence=1` has landed the
  anchor no longer matches twice and `occurrence=2` is refused. It used to apply the first entry,
  refuse the second and report a partial application, leaving the file half-edited. The remedy names
  the two calls that work - lengthen each anchor, or send the second on its own, where it is
  `occurrence=1`. Locked by
  `TwoBatchEntriesAnchoringOnTheSameOccurrence_AreRefusedBeforeAnythingIsWritten` (I477).

- **`replace_symbol add=` resolves a NESTED TYPE target's container to its declaring type.** It used
  to report the nested type as its own container - `these targets do not share one: the enum
  EntryKind, ResponseBuilder, ResponseBuilder` - because the container walk was `FirstAncestorOrSelf`,
  which returns the node itself when the node is already a type declaration. A batch mixing a nested
  type with members of the same outer type is legal and now lands; a target that is a TOP-LEVEL type
  still answers the self-replacement refusal it always did, and an ENUM MEMBER target still answers
  that its container cannot take member declarations. Locked by
  `ABatchMixingANestedTypeWithItsSiblings_AppendsToTheirDeclaringType` and
  `ReplaceSymbol_WithAdd_RefusesAnEnumMemberTargetAndAppendsANestedTypeTargetToItsDeclaringClass`,
  the latter replacing an expectation that had codified the same defect (I479).

- **`build`, `run_tests`, `rerun_failed`, `list_tests` and `clean` retry a locked output against the
  workspace the call RESOLVED to, not only when it is the sole one loaded.** The retry used to be
  refused outright whenever a second workspace was loaded - `more than one workspace is loaded, so the
  test run was not retried` - even though the call had already resolved to exactly one workspace, by
  an explicit `workspace:` or by a path hint; an un-hinted call on two roots never reaches that point,
  because it is refused earlier as `AmbiguousWorkspace`. Only the resolved workspace is unloaded, so a
  sibling session's undo history and realized compilations are untouched, and an output still locked
  after the retry answers the holder list as before. Measured motivation: one occurrence cost three
  calls and two model gaps for one verdict, plus 21.9 s of dead build, while the second workspace held
  no lock on the target's output at all. Locked by
  `ALockedOutput_WithASecondWorkspaceLoaded_IsStillRetriedAgainstTheWorkspaceTheCallResolvedTo`,
  which is Windows-only because `FileShare.None` is a mandatory lock only there (I484).

### Changed

- The four advertised-surface ceilings moved for the four new optional parameters (`fix`, `cellChars`,
  `stamp`, `ifUnchangedSince`) and the tool descriptions that make them discoverable. Measured after
  trimming every new description: `tools/list` 29 400 → 29 700, the markup-narrowed surface
  24 250 → 24 600, the `.terse.json`-narrowed surface 24 800 → 25 250, and `SKILL.md` 29 600 → 30 100.
  The trim itself gave back ~230 tokens on every surface, so the residual is the real cost of five
  shipped improvements; the README and NUGET_README numbers were re-stated to match, and the NuGet
  one had been stale at 27 800 since an earlier move.



## [0.55.0] - 2026-08-29

### Added

- `add_member` accepts `symbolId=` as an alias for `typeSymbolId=`, and `get_diagnostics` accepts
  `severity=` as an alias for `minSeverity=` — the names their sibling tools already take. Measured
  over 637 transcripts in a fortnight, guessing those two was **48 of the window's 412
  `InvalidArgument` rejections**: `add_member symbolId=` 41 and `get_diagnostics severity=` 7, the
  latter against an `analyze` that has declared `severity=` all along. The asymmetry is what earned
  the rejection, so the fix is the alias, not a description (I468).

- **`rerun_failed` takes `tests=[...]` and `exclude=[...]`**, filtering the remembered failure list
  rather than replaying it whole. `tests=` keeps the remembered failures whose name contains one of
  its entries - a test name, a class or a namespace prefix - and `exclude=` drops them; both are
  capped at 10 and refuse a blank entry by index, exactly as `run_tests tests=` does. A filtered
  re-run is never condensed to the bare verdict: it ends with
  `NOTE partial rerun - N of M remembered failure(s) re-run; the K not named here were NOT verified`,
  because a failure you did not name is exactly the one a partial re-run hides. A filter that matches
  no remembered failure is refused naming how many are remembered, instead of silently replaying all
  of them. Measured motivation: one red round in this repo cost a 603 s full-suite replay plus 336 s
  of four hand-written `run_tests filter=` calls, because `rerun_failed` could only replay all twelve
  failures including the four the same edit had already re-pointed (I458).

- **`get_symbol` takes `symbolIds=[...]`** - the last symbol-addressed read tool without a batch.
  Each id gets its own block, an id that does not resolve is reported inline as `NOT_RESOLVED` rather
  than failing the call, and the summary counts the ids that resolved. It was the asymmetry itself
  that earned the rejection: `get_symbol_source` has had `symbolIds=` all along and `get_type_outline`
  gained it in I445, so a batch aimed at `get_symbol` cost a refusal plus a re-issue as separate calls
  (I460).
- **`format` takes `paths=[...]`** - up to 10 files, directories or globs in one pass, resolved by the
  same scope helper `analyze paths=` uses, so an entry carrying a comma or a brace is refused by name
  rather than mis-scoped. Guessing it was **12** of the fortnight's `InvalidArgument` rejections
  (I468).
- **`find_registrations` takes `symbol=` and `name=`** as aliases for `query=`, the names its
  neighbouring symbol-addressed tools declare; `query` is now optional and a call with none of the
  three answers `ERROR InvalidArgument` naming all three instead of a binder error. **15** rejections
  in the window (I468).
- **`edit_text` takes `context=N`** (1-10, default 0), returning the N lines around each applied
  change in their **POST-edit** state, numbered - the confirm-read a one-line success otherwise costs.
  Measured: `edit_text` was followed by a `read_text` **771** times in a fortnight, **238 of them on
  the same path**, and `read_text` is 42% of all tool-result volume. It is not a diff - the diff stays
  behind `verbose=true` - and it is opt-in, because 69% of those edits wanted no window at all
  (I469).
- **`run_tests` takes `force=true`**, which opts out of the unchanged-run answer below. `rerun_failed`
  deliberately has no such parameter and is never memoized: the failure list it replays is rewritten
  by every other run and no argument of the call names it, so an arguments-plus-tree key cannot tell
  two re-runs of different failure sets apart (I464).

### Changed

- `SKILL.md` now carries a **worked example** for issuing independent calls in one message, and its
  parallelism numbers are re-measured, and **corrected**: grouped by API `message.id` rather than by
  transcript record, a fortnight carried **52 292** tool-bearing assistant messages and **60 912**
  calls - **1.165 per message**, **14.3%** carrying more than one, **44 810** carrying exactly one -
  each single-call message paying a **6 136 ms** model gap. The `99.992% unspent` figure this repo
  scanned with for three rounds was a counting artifact and is logged as I473. Prior
  rounds shipped the annotation (`readOnlyHint`) and a per-response plural steer and neither moved
  the rate; the one form with a published number — a concrete example — had never been tried. The
  measured payoff is now stated in the skill: three calls per turn cut wall clock **40.6%** and
  turns 45.7 → 23.8 while accuracy rose (arXiv:2602.07359), and one batched call measured **104.5 s
  against 245.1 s** for the same work split across 38 (arXiv:2511.19477) (I465).

- **BREAKING (response format) - a repeat of a `run_tests` call that already answered GREEN is no
  longer re-run.** When the arguments match a call earlier in this session and
  nothing has been written since - `EditPulse` unmoved and every loaded workspace's per-kind
  change-generation counters unmoved - the answer is
  `run_tests UNCHANGED  nothing was written since this exact call <n>s ago - previous: <verdict> - force=true re-runs it`,
  in one line, and `force=true` runs it anyway. Only a **green, single-line** verdict is ever
  replayed: a failure, a timeout, a locked output, a partial re-run or any answer carrying a caveat
  re-runs every time, so nothing a caveat would have told you can be hidden by the memo. The stamp
  carries each loaded workspace's `LoadedUtc` beside its generations, sorted by root, so an
  unload-and-reload - which reseeds the counters to zero - can never reproduce an earlier stamp.
  Measured
  motivation: `run_tests` is **149.55 h = 49.8% of ALL tool wall time** over a fortnight, **2 069 of
  its 4 409 calls were byte-identical repeats**, and the p25 gap between two consecutive runs in one
  session is **42 seconds**. Four prior rounds shipped guidance against re-running and the repeat rate
  moved 48.7% -> 46.9%; this is the mechanism that guidance could not be (I464).
- **`search_text` and `search_regex` steer to `containers=true`** when the glob restricts the search to
  `.cs` files and the call did not pass it. Measured on `ToolGuard.cs` this run: 3 searches plus 3
  ranged reads - 6 round trips, ~4 400 tokens - to locate four declarations one `containers=true` call
  would have named. The steer is framing, fires only where a container exists to name, and never on a
  search that already asked (I459).
- **A batched symbol read counts the ids it ANSWERED, not the ids it was asked for.**
  `get_symbol_source symbolIds=["A", "NoSuchType"]` answered `2 symbols` having returned one;
  `get_type_outline` did the same. Both now answer `1/2 symbols` / `1/2 types` through a new
  `ResponseBuilder.Answered`, which renders a partial batch **without** the word `truncated` - a
  narrower call would not return more. An all-resolved batch is byte-identical to
  before in both modes: compressed it is `2 symbols`, and `verbose=true` still restores
  `2 symbols (truncated=false, total=2)`. A partial batch reads `1/2 symbols` compressed and
  `1/2 symbols (resolved=1, total=2)` verbose - deliberately NOT `truncated=`, because a narrower call
  would not return more (I462).
- **The bare-`sleep` guard no longer reads an unrelated loop keyword as cover.** It exempted any
  command containing `while`/`until`/`for`/`foreach` anywhere, so
  `for i in 1 2; do echo $i; done && sleep 300` was allowed. A sleep segment that occurs **after the
  last `done`** is now denied, while the sanctioned shape - the pause inside a loop that also detects
  the process dying - still passes, and a loop with no `done` keeps the old exemption. It is a
  narrowing, not a closure: a sleep placed *before* a later loop, as in `sleep 300 && for i in 1; do
  :; done`, is still allowed, because anchoring on the last `done` is the only rule that cannot deny
  the sanctioned shape. **230** bare
  sleeps declaring **10.2 h** were measured in a fortnight against a guard that was already installed
  and is not `cwd`-scoped (I472).
- **The six longest parameter descriptions were cut** - `read_text`'s `maxChars`, `columns` and
  `bytes`, `search_text`/`search_regex`'s `queries`, and `write_text`'s `files` - removing **1 747
  characters (~437 tokens) from every request**, since the behaviour they restated is already in the
  tool description and in `SKILL.md`. `parameterDescriptions` is the largest component of the
  28 921-token advertised surface at **11 566 tokens (40%)**, ahead of `toolDescriptions` (34%); the
  tool descriptions themselves were left alone, because restructuring rather than cutting is what the
  evidence supports there (I470).
- **`ToolCensusE2ETests` discovers the verdict-answering family from `tools/list`** - every advertised
  tool declaring both `configuration` and `targetFramework` must be covered by `ToolCensus.VerdictPrefixed`
  or `ToolCensus.ProcessProbes`, and every `VerdictPrefixed` entry must still be one of them. A fifth
  build or test tool can no longer be added without a verdict census calling it (I461).
- **`SKILL.md` names the measured cost of stopping to ask.** `AskUserQuestion` cost **12.91 h over 90
  calls** in a fortnight - p90 **1 011 s**, max **4.23 h on one question** - more wall clock than every
  `analyze`, `cleanup`, `format`, `get_diagnostics`, `gate` and `list_tests` call combined (I471).

- **Tests locking this release.** `RerunFailed_WithTestsAndExclude_ReplaysOnlyThoseAndNamesWhatItSkipped`
  and `RerunFailed_WhoseFilterMatchesNoRememberedFailure_IsRefusedInsteadOfReplayingEverything` for the
  filtered re-run; `RunTests_RepeatedWithNothingWrittenInBetween_AnswersUnchangedInsteadOfRunningAgain`,
  `RunTests_RepeatedWithForce_RunsAgainInsteadOfReplayingTheVerdict` and
  `RunTests_ThatFailed_IsNeverReplayedAsUnchanged` for the unchanged-run memo;
  `GetSymbol_WithSymbolIds_DescribesEachAndCountsOnlyTheOnesThatResolved`,
  `GetSymbolSource_WhenOneIdDoesNotResolve_CountsWhatItAnsweredNotWhatItWasAsked` and
  `GetTypeOutline_WhenOneIdDoesNotResolve_CountsWhatItAnsweredNotWhatItWasAsked` for the batch counts;
  `SearchText_ScopedToCSharpFiles_SteersToTheParameterThatTurnsHitsIntoIds`,
  `SearchText_ThatAlreadyAsksForContainers_DoesNotSteerToThemAgain` and
  `SearchText_OverFilesThatCarryNoDeclaration_DoesNotSteerToContainers` for the containers steer;
  `EditText_WithContext_ReturnsThePostEditLinesAroundEachChange` and
  `EditText_WithoutContext_StillAnswersInOneLine` for `context=N`;
  `FindRegistrations_TakesSymbolAndNameAsAliasesForQuery`,
  `FindRegistrations_WithNoQueryAtAll_NamesEveryNameItAccepts`,
  `Format_WithPaths_ScopesOnePassToEveryEntry` and
  `Format_WithMorePathsThanItAnalyzesInOneCall_IsRefusedByName` for the aliases;
  `Bash_WithASleepAfterTheLoopHasClosed_IsDeniedInsteadOfReadingTheKeywordAsCover` and
  `Bash_WithASleepBeforeTheLoopCloses_StaysAllowed` for the guard, both directions; and
  `EveryToolWhoseSuccessIsAVerdict_IsDiscoveredFromTheAdvertisedSurface` for the new census.

## [0.54.0] - 2026-08-29

### Added

- `add_member` accepts `declarations=[...]` as an alias for `declaration`, spelled the way
  `replace_symbol` spells its batch. Entries are joined into the single compile-gated edit
  `add_member` already applies, and the tool is now enrolled in the repeat steer's plural map, so a
  run of consecutive `add_member` calls is steered to the batch like every other plural tool. Like
  every sibling batch parameter, it refuses a blank entry by index rather than dropping it silently,
  and caps the batch at 20 declarations (I433).
- `gate` accepts `changed=`, which documents the scope it already has rather than changing it:
  `changed=true` is accepted and changes nothing, and `changed=false` is refused naming
  `solution=true` as the whole-document mode, instead of answering `unrecognized changed` (I434).
- `SchemaCensusE2ETests` closes the other direction of the read-only writer census. Every advertised
  tool classified mutating or destructive must now be enrolled in `ReadOnlyServerE2ETests.Writers`
  or carry a reasoned entry in `ToolCensus.RunsUnderReadOnly`, ratcheted by `MaxReadOnlyExclusions`
  and asserted to name only live, still-mutating tools; a third test fails a `Writers` entry that is
  no longer an advertised mutating tool. Previously only tools declaring `dryRun` were proven, which
  left `undo_last_change` — a real writer declaring none — unproven (I436).
- `find_files` accepts `globs=[...]` - up to 10 globs answered in ONE response, each under its own
  header line with its own count, so a glob that matched nothing is visible rather than
  indistinguishable from one never asked. Measured: 809 `find_files` calls in a week, 0% batched,
  93 consecutive runs totalling 221 calls (I445).
- `get_type_outline` accepts `symbolIds=[...]` - up to 20 types in one response, each under its own
  header line, an id that does not resolve reported inline as `NOT_RESOLVED` rather than failing the
  call. Measured: 129 calls, 0% batched, 16 runs totalling 38 calls (I445). Both tools are now in the
  repeat steer's plural map.
- `run_tests` accepts `tests=[...]` - several tests, classes or namespace prefixes, at most 10,
  combined into ONE filter expression and one verdict line. Each entry is matched exactly the way
  `test=` matches it, a blank entry is refused by index, an 11th is refused rather than truncated, and
  it cannot be combined with `filter=`. Measured: four sequential single-class re-verifications cost
  25.4 minutes of wall clock against ~600 s for one run. Locked by five `BuildToolsTests` on
  `Selection` and by `RunTests_WithSeveralTests_RunsAllOfThemInOneCall` (I454).

### Changed

- An `edit_text row=` or `rows=` identifier matching more than one table row is still refused whole,
  because a half-moved backlog is worse than a refused one — but the refusal now names each matching
  row's line number and first-cell preview, and computes the longer identifier that resolves to
  exactly one row (`pass row="**I410**"`). An ambiguous 22-row batch therefore costs that identifier
  on the retry rather than a full re-send of its payload (I432).
- The repeat steer names the concrete call instead of a placeholder: when every call of a run carried
  a short identifier argument, it answers `these are ONE call: paths=["src/A.cs", "src/B.cs"]` with
  the run's own distinct values. It falls back to `pass paths=[...]` when a call carried no such
  argument, when the values repeat (a repeated batch is not a batch), and when a value is longer than
  80 characters, so a payload-carrying argument is never echoed - `add_member`, `write_text`,
  `edit_text` and `resx_set` are excluded from the value map outright (I437).
- `SnippetSearch` no longer materialises a string for the candidate indent at every line start of
  the re-indent fallback. The indent is carried as an offset and length into the file's own text and
  materialised once, for the winning region only — up to ~5 000 small allocations removed per
  failed-anchor `edit_text` on a large file, at no behavioural cost (I435).
- `SKILL.md` names the parallel case with the shapes the corpus shows instead of the generic
  phrasing that measured **36 140 of 36 140** single-call tool-bearing messages (100.000%): a
  `search_text` beside a `read_text` of a **different** file — 1 395 measured adjacent pairs, none
  sharing a target — and a `find_files` or `search_symbols` beside a read you already owe (I438).
- A byte-identical `build`, `run_tests`, `rerun_failed`, `list_tests` or `clean` call inside one
  session is answered with `repeat #N of this exact call Ns ago - previous verdict: ...; nothing was
  written in between`, counting the documents written since the previous identical call rather than
  caching its result. It is appended as a second content block, the way the repeat steer already is,
  so the verdict stays the FIRST line - `build` and `run_tests` no longer answer a success as a
  single line with no newline at all, and their two assertions now check the verdict line and that
  every later line is framing. `ToolCensusE2ETests.EveryVerdictPrefixedTool_StillAnswersWithTheVerdictItIsExemptFor`
  censuses that shape over every verdict-prefixed tool through the shared `ToolCensus.IsFraming`. Measured: 1 485 of 3 050 `run_tests` calls and 772 of 1 040 `build` calls in one
  week were byte-identical in-session repeats - 18.83 h. Locked by `IdenticalCallTests` and
  `Build_CalledTwiceWithIdenticalArguments_SaysItIsARepeatAndThatNothingWasWrittenInBetween` (I439).
- `diff_text maxLines` defaults to 3000 instead of 1000, which truncated 85.4% of real calls at a mean
  payload of 10 032 characters, and every truncation steer that offers `maxResults=` now names the
  value that returns the rest (`narrow with glob= or maxResults=9`) instead of the bare parameter. A
  caller who chose the cap is still never told to raise it (I440).
- The guard's deny text is a worked example: the denied command's own arguments are translated into
  the replacing call - `git log --oneline -1` answers `history maxResults=1`, `git log -3 -- src/A.cs`
  answers `history maxResults=3 path=src/A.cs`, `git show <sha>` answers `history commit=<sha>`, and
  `git diff main...HEAD` answers `diff_symbols baseRef=main...HEAD`. Measured: 297 guard denials in one
  week, each a denied call the agent then re-issued as a terse call (I441).
- In a .NET tree the guard denies a shell text tool even when the command names no .NET file, as long
  as it names a path operand - `grep -rn TODO docs/`, `ls src`, `cat appsettings.json`. A text tool
  that reads STDIN is untouched, so `git branch -a | head -40` still runs, because nothing replaces it.
  Measured: 3 057 shell-text `Bash` calls in one week, 16.58 h, at 34x the latency of the tool that
  replaces them (I446).
- The guard's rewrite fence masks FD-duplication redirections (`2>&1`, `N>&M`) before its hazard scan,
  so one of them no longer refuses a whole batch that is otherwise rewritable; a redirection to a FILE
  still refuses it whole, because stripping the pipeline would silently discard the write. Measured:
  2 128 of 4 608 `Bash` calls carry `2>&1`, and 1 434 compound commands were fenced off by a
  redirection alone (I452).
- A command substitution no longer shadows the real command: `$( ... )` is masked as a span, so
  `VAR="$(cat secrets-file)" dotnet test` is denied as `run_tests` rather than reported as a
  shell-text-tool denial quoting the credential read. A substitution that IS the whole command still
  routes on what is inside it, so `$(git status)` is still denied (I453).
- A markdown file over 8 000 characters read whole answers its section map plus a steer instead of its
  text, the way a whole `.cs` read already answers its outline; `verbose=true`, a line range, `tail=`,
  `section=` or `columns=` opt back into the text. Measured: `read_text` is 42.3% of all tool-result
  volume, 57.9% of it whole-file reads, and markdown costs 5 699 characters per path against 3 278 for
  a `.cs` path that already steers (I444).
- `diff_symbols` folds every hunk that lands in the SAME declaration onto one record carrying the id
  once and its hunk line ranges after it, the way `analyze` folds findings sharing an id; unmapped
  `HEURISTIC` hunks stay one per hunk. Measured on a 14-file change set: 37 records for 20 distinct
  declarations, 17 of them a repeated id of up to 138 characters. The folded records of a file are
  emitted after its unmapped ones, so within a file the order is now HEURISTIC-then-EXACT rather than
  hunk order. Locked by
  `DiffSymbols_ForTwoHunksInsideOneDeclaration_FoldsThemOntoOneRecordCarryingTheIdOnce` (I456).
- `SKILL.md`'s token budget rises to 28 300 and the advertised-surface budgets to 29 300 / 24 150 /
  24 650, because the surface gained three batch parameters and eight behaviours the skill has to
  teach. A skill that does not describe the tools as they behave now is worse than a bigger one.

### Fixed

- `get_symbol_source` on a FIELD returns the whole declaration - modifiers, type, declarator,
  initializer and semicolon - instead of the initializer clause alone, so the documented
  read-then-`replace_symbol` round trip holds for fields as it already did for properties and methods.
  A field declaring several variables still answers its declarator, because the whole declaration
  would carry its siblings. Locked by
  `GetSymbolSource_ForAFieldWithAnInitializer_ReturnsADeclarationReplaceSymbolAccepts` (I455).

## [0.53.0] - 2026-08-28

### Added

- **The three XAML writers are now read-only tested, and the enrolment is census-gated.**
  `xaml_set_property`, `xaml_add_element` and `xaml_remove_element` were absent from
  `ReadOnlyServerE2ETests.MutatingTools()`, so nothing proved they refuse under `--read-only` before
  looking at their arguments. All three are enrolled with their own argument cases - the shared
  fallback arguments were rejected by the binder before the read-only gate was reached, which is what
  the theory exists to catch. Because a hand-enrolled list is exactly the gate shape `CLAUDE.md`
  forbids, the set is now census-gated:
  `SchemaCensusE2ETests.EveryAdvertisedToolThatDeclaresDryRun_IsProvenRefusedUnderReadOnly` discovers
  every advertised tool declaring `dryRun` from `tools/list` and fails on one the read-only theory
  does not enrol. Found while investigating `I416`.
- **`write_text delete=true` removes an EMPTY directory.** A folder left behind after its last file was
  deleted was the one file-system action no tool served, and it needed `Bash: rmdir`. A non-empty
  directory is refused naming up to four entries it still holds - no tool here removes more than it was
  pointed at. Closes `I411`.
- **The worked example of the five least-derivable tools is now advertised, not only offered after a
  rejection.** `find_files`, `search_text`, `search_regex`, `package_add` and `package_remove` carry
  `example: …` in their description, appended by a `tools/list` filter from the same `ToolExamples`
  entry the `remedy:` uses, so the two cannot drift. The ten `razor_*` examples stay behind the remedy.
  Census-gated by `ToolCensusE2ETests.EveryPromotedExample_ReachesTheAdvertisedDescriptionRatherThanOnlyARejectedCall`.
  Measured cost of this release as a whole - the five examples plus the `analyze`, `read_text` and
  `write_text` description edits - is `tools/list` moving from 28 800 to **28 921** tokens over 88
  tools: 121 tokens, about half of one tool, against this repo's own break-even of 32 calls per 508
  sessions. `AdvertisedPayloadBudget` is therefore re-asserted at 29 000, the two narrowed-surface
  budgets at 23 900 and 24 400, and `SkillTokenBudget` at 27 700. Those four numbers are the new
  ratchet, not headroom. Closes `I427`.
- **A census gate that every truncated answer names what widens it.**
  `ToolCensusE2ETests.EveryTruncatedAnswer_NamesTheCallThatWidensIt` discovers every advertised tool
  declaring `maxResults`, calls it at `maxResults=1`, and fails on a truncated answer carrying neither
  `narrow with` nor `next:`. It probes 15 tools and was observed red for all 15 with the steer
  neutered. Closes `I425`.

### Changed

- **`edit_text` matches an anchor pasted from a dedented `get_symbol_source` read.** When the exact and
  line-ending-relaxed searches both miss, `SnippetSearch.Find` now matches the anchor line by line
  allowing ONE uniform whitespace prefix, and `edit_text` re-indents `newText` by that same prefix -
  unless `newText` already carries it - and reports what it did as a `NOTE`. Six such anchors failed in
  one measured run at ~1 500 tokens and 4 extra calls. Response format: a re-indented edit keeps the
  full response instead of the one-line success form, because it carries something to act on. Closes
  `I410`.
- **A zero-match multi-line anchor gets the closest REGION and its line range.**
  `SnippetSearch.NearestRegion` slides the anchor's trimmed lines over the file and, when at least half
  match, answers `the file's closest region is lines N-M, where K of the anchor's L lines match -
  re-read exactly that with read_text startLine=N endLine=M verbose=true`. A single-line anchor still
  falls through to the existing closest-lines answer. Closes `I421`.
- **`read_text columns=` honours `maxChars`.** The projection that exists to make a large checked-in
  table cheap to scan returned 69.3 KB on this repo's own archive and spilled to a tool-results file. It
  now stops on the read's character budget, reports
  `N/T rows truncated - narrow with maxLines=, columns= or section=`, and a character-clipped projection
  ends with `next: search_regex matchesOnly=true unique=true`. Closes `I430`.
- **A saturated `analyze paths=` batch names the one call that answers the whole sweep.** A call whose
  combined `path` plus `paths` reaches the 10-path cap ends with `next: analyze changed=true`. A 21-file
  end-of-task sweep cost 3 calls before. Closes `I412`.
- **A compound the guard cannot fence now names the segment that forced the whole-command refusal.**
  `NO part of the command ran` used to name only the replacing tool, so a 25-line commit message had to
  be re-sent verbatim; it now reads `…, because it carries '<' at offset 41, in "…" - re-issue that ONE
  segment on its own`. The rewrite path was not widened. Closes `I431`.
- **Two new tests were made checkout-independent.** `SnippetSearchTests` held its fixture in raw string
  literals, whose newlines are whatever the runner checked the file out as - CRLF on the windows leg,
  LF locally - so an assertion comparing a matched slice against a `\n`-escaped expectation was red on
  windows only. The fixture is now escaped `\n` strings, which the compiler fixes on every platform.
  The line-ending E2E made the mirror mistake in the other direction: it wrote a probe with `\r\n` and
  asserted `\r$`, but `write_text` gives a NEW file the workspace's dominant ending, so on the LF legs
  the probe was never CRLF and the assertion could not match. It now asserts that the edit leaves the
  file's own CR-terminated line count and byte length unchanged, whatever those are - still
  mutation-sensitive on a CRLF checkout (removing `LineEndings.Adopt` takes the count from 6 to 3) and
  never wrong on an LF one.


## [0.52.0] - 2026-08-28

### Added

- **`BacklogShapeTests` now census-gates backlog id uniqueness.** The rule that ids are "allocated in
  sequence across both files" had no test, and two parallel sessions independently allocated `I399`
  and `I400` on the same day without anything catching it. The new gate reads both files and fails on
  any id allocated twice, minus `CollidedBeforeThisGate` - ten ids that collided before the gate
  existed (`I28`, `I38`, `I70`, `I74`, `I81`, `I81/I82`, `I93`, `I216`, `I217`, `I314`) and which the
  append-only archive rule forbids renumbering. A second test asserts that set only ever shrinks, so a
  new duplicate is a build failure rather than a historical row.
- **`search_text` and `search_regex` name the declaration each hit sits in.** `containers=true` prints
  the C# declaration containing every hit - `Type.Member`, read from syntax - between the position and
  the matched line, so a text hit is an id `get_symbol_source` takes rather than a coordinate that cost
  an outline plus a ranged read to resolve. Only a `.cs` file carries one, and it is refused beside
  `countOnly=`, which returns no matched line. Closes `I392`.
- **`search_text word=true` matches whole words.** A literal is kept only where the characters either
  side of it are neither a letter, a digit nor an underscore, so a short literal no longer drags in
  every longer identifier that contains it; it applies to `query=` and to every entry of `queries=`.
  `search_regex` answers the same question with `\b` and does not declare it. Closes `I393`.
- **`edit_text force=true` is documented as the sanctioned way to amend a declaration's attributes.**
  Editing a tool `[Description]` through `replace_symbol` costs the whole declaration - measured at
  ~1 175 tokens for one `read_text` parameter - while a short unique anchor addresses the same
  attribute for about 30. The tool description, `SKILL.md` and `CLAUDE.md` now say so, and
  `FileToolsE2ETests.EditText_WithForce_AmendsADeclarationsAttributeWithoutResendingTheDeclaration`
  pins the path. Closes `I394`.
- **A `CS0104` rollback names the `usings=` entry that caused it.** When every new error is an
  ambiguity and the added import declares one of the candidates, the remedy now reads `the ambiguity
  was introduced by usings=["X"] which this edit added - retry with usings=[] and the retryWith token
  below to drop it`, instead of the generic "fix the edit" that named nothing actionable. `usings=[]`
  on a retry already dropped the held imports; that is now documented and pinned by a test. Closes
  `I395`.
- **A rollback remedy names only parameters the rejecting tool declares.** `write_text` and `edit_text`
  take neither `usings=` nor `retryWith=`, so a missing-import rollback under them no longer answers
  `retry with usings=[...] and the retryWith token below` - an argument their schema refuses - and says
  to put the directive in the content instead. The same scoping covers the broken-caller and the
  generic arms, so a `write_text` or `razor_*` rollback is no longer told to send a `replace_symbol
  symbolIds/declarations` batch it cannot send. Closes `I404`.

- **A listing no longer argues with a `maxResults=` you passed.** `search_text`, `search_regex`,
  `find_files`, `changed_files` and `history` steered you to raise a cap you had just chosen -
  `history tags=true maxResults=3` answered `3 tags` and then `more tags exist than were listed - raise
  maxResults=`. The count that says the cap bit stays; the advice to widen it is suppressed when the
  bound came from the caller. Closes `I409`.
- **`history describe=true` answers HEAD's position.** Nothing answered `git describe` - the nearest
  tag, the commits since it, the short sha and whether the tree is dirty - which is the MinVer question
  this repo asks at every release and the one a `git tag --list` denial used to take down with it. One
  line, through the same `GitRunner` as every other git answer, and the guard now denies `git describe`
  naming it. Closes `I408`.
- **A denied compound always names the segments nothing replaces.** The advisory text printed the
  allowed remainder only when the whole command was `&&`-chained, so an unfenceable compound - one
  carrying a redirect or a pipe - was denied whole with no word about the part the server cannot
  answer, while the denial text promised otherwise. `Fenced` still governs what may be REWRITTEN and
  re-executed; the advisory now lists every segment either way, chained when that is sound and one by
  one when it is not. Closes `I407`.
- **`diff_text` and `diff_symbols` take `staged=true`.** A `git diff --cached` asked for its HUNK TEXT
  was denied by the guard and handed `changed_files staged=true`, which answers per-file counts - the
  one question a pre-commit review must ask and the surface could not answer. Both tools now prepend
  `--cached` exactly as `changed_files` does, the guard row names all three staged forms, and the
  `baseRef` description on both is corrected: an empty `baseRef` compares the working tree against the
  INDEX, not against HEAD, so a fully staged change set reads `0 lines`. Closes `I406`.
- **`allowPolicy` reaches every tool the code policy can block.** `write_text`, `extract_interface`,
  `move_type_to_file`, `move_type_to_namespace` and `change_signature` built their `EditOptions` with
  `AllowPolicy` defaulted false, so a policy-violating refactor - `move_type_to_file` on a legacy type
  - was unbypassable. Closes `I401`.
- **The `allowPolicy` census discovers its subject instead of listing it.**
  `SchemaCensusE2ETests.EveryToolTheCodePolicyCanBlock_TakesAllowPolicy` reads `tools/list`, takes
  every tool declaring `dryRun`, and fails on one that declares no `allowPolicy` and sits in no
  reasoned exemption - replacing a test that named five tools by hand and could not see the five it
  was missing. `ToolCensus.PolicyExempt` carries 23 entries, each with a written reason and ratcheted
  by `MaxPolicyExemptions`. Closes `I402`.
- **The E2E suite runs at half the machine's lanes.** `tests/TerseSharp.E2ETests/xunit.runner.json`
  sets `maxParallelThreads` to `0.5x`, which on a two-to-four-core CI runner is what stops several
  server fixtures, MSBuild loads and background update checks from contending for the same cores - the
  measured cause of a windows-only red on a different pre-existing test almost every release attempt.
  It scales with the machine, so a developer box keeps half its cores rather than a fixed cap. Closes
  `I400` together with the `.csproj` serialization above.
- **The batch-build-timeout test no longer races the runner.** `fixtures/SelectionSolution` gained a
  `Directory.Build.targets` whose `TerseStallBuild` target sleeps 90 s when `-p:TerseStallBuild=true`
  is passed, and the test passes that property, so the build phase cannot finish inside the budget on
  any runner. Before, the test drove a two-project batch with `timeoutSeconds=1` and hoped the build
  was the slow half - on the macos leg of CI run 33065740734 the tiny fixtures built inside the second
  and the RUN timed out instead, reddening a leg the change set had not touched. Closes `I399`.
- **A locked `build` classifies a bare `dotnet` holder against the process table.** Telling "another
  session's live E2E run" from "a stranded fixture host" cost two `Get-CimInstance` calls (~700 tokens);
  the holder line now names any test host running out of the same tree, by name and pid, and says to
  wait for it - or states that none is running, so stopping the holder is the safe move. The
  association is by tree, not by parentage, and is tagged `HEURISTIC` for that reason. The match is on
  the executable's file name, not on `Process.ProcessName`, which Linux truncates to 15 characters and
  macOS to 16 - `TerseSharp.UnitTests` would otherwise never match off Windows. Closes `I405`.
- **Two concurrent writes that add a `.cs` file to the same project no longer race its `.csproj`.**
  `LoadedWorkspace.TryApplyAsync` now takes a per-project-path gate (`ProjectFileGate`) around the
  snapshot, the apply and the restore, so two adds under one SDK-globbing project cannot both be
  replacing that file; a losing race answers `EditConflict` rather than letting an
  `UnauthorizedAccessException` surface as `ERROR InvalidArgument`, whose remedy - "use search_symbols
  or find_files to get a valid id or path" - was a confidently wrong answer for a write race. Closes
  `I398`.
- **`read_text bytes=true` answers under `ref=` too.** The stamp was silently dropped on the `ref=`
  shape, making the parameter's own "on every shape read_text returns" false there. It now reports the
  BLOB's size at that revision through `git cat-file -s` - not `Encoding.UTF8.GetByteCount` of the
  decoded text, which a CRLF checkout makes wrong - and answers `bytes=UNRESOLVED` rather than nothing
  when git cannot size it. Closes `I397`.
- **`get_symbol_source symbolIds=` keeps its batch contract at length one.** A single unresolvable id
  answered `ERROR SymbolNotFound` instead of the batch's own `NOT_RESOLVED` line, so a caller had to
  handle two answer shapes for one parameter; `symbolIds=` now routes through the batch renderer
  whatever its length. Closes `I396`.

### Changed

- **A rejection's `retryWith` token is alone on its own last line.** The sentence explaining what is
  held moved to the line above it, so reading the token to the end of the line - the obvious
  extraction, and the one `SKILL.md` invites - can no longer capture the note. Closes `I403`.


## [0.51.0] - 2026-08-27

### Added

- **Code policy — reject an edit that violates the project's standards, with the reason and the fix.**
  Opt in with a `policy` section in `.terse.json`; with no section, nothing changes. Twelve rules,
  `TERSE100`-`TERSE111`: cognitive complexity, method statements, methods per type, constructor
  dependencies, parameter count, method-name length, meaningless type suffixes, naming per
  declaration kind, `async void`, condition operands, chained references and nesting depth.
  Every default is taken from the JetBrains ReSharper/Rider inspection model rather than invented:
  the limits mirror `MaximumMethodStatements`, `MaximumMethodsInClass`,
  `MaximumConstructorDependencies`, `MinimumMeaningfulMethodNameLength` and
  `MeaninglessClassNameSuffixes`, and each rule's default action is derived from the matching
  inspection severity - `ERROR`/`WARNING` reject, `SUGGESTION`/`HINT` warn.
- **Cognitive complexity is expressed as a percentage of a threshold, exactly as the JetBrains
  CognitiveComplexity plugin reports it.** `cognitiveThreshold` defaults to `10` and the rule's
  limit defaults to `150` percent - the plugin's own *Refactor me?* band - so a member scoring
  above `15` is rejected. `CognitiveComplexity.Of` implements the plugin's counting rules, pinned
  by unit tests: `if`/loops/`switch` statement/`catch` cost `1 + nesting` and nest, `else` and the
  `if` of an `else if` cost a flat `1` and do not nest, `goto`, `break`, recursion and each run of
  `&&` or `||` cost a flat `1`, lambdas nest without cost, and `try`, `continue`, `?:`, `??`,
  `switch` expressions and pattern combinators are free.
- **`allowPolicy=true` on `replace_symbol_body`, `replace_symbol`, `add_member`, `delete_symbol`
  and `rename_symbol`** applies an edit the policy would reject. It is never silent: the response
  carries `WARNING policy overridden` naming every rule bypassed, and a project that sets
  `policy.allowOverride=false` refuses the override and says so in the `remedy:`. A rejection is
  held like a `CompileRegression`, so the corrected retry costs a `retryWith` token rather than the
  whole declaration.


- **`read_text tokens=true`** ends the answer with `tokens=N` for the **whole** file, whatever range
  was read - the same `(characters + 3) / 4` count the shipped-doc and tool budgets assert. It rides
  on every shape `read_text` returns, once per `paths=` entry, and on the outline a whole `.cs` read
  answers instead of its text, so a budgeted document is measured in one call rather than by a build
  plus a ten-minute E2E cycle. It rides on the `ref=` shape too, where the historical text it just
  returned is what is counted, and the `.cs` outline counts the file on disk so the two stamps of one
  answer never come from different sources. Covered by
  `BacklogClosureE2ETests.ReadText_WithTokens_AnswersTheWholeFilesBudgetCountWhateverRangeWasRead`
  and `BacklogClosureE2ETests.ReadText_WithTokensOnACsFile_StampsTheOutlineItAnswersInstead`.
  Closes `I391`.
- **`search_symbols path=`** answers the matches that document declares first and searches the whole
  solution only when it declares none - the `path=` that `get_symbol`, `get_symbol_source` and
  `get_type_outline` already take. A path naming no document of the workspace answers
  `ERROR DocumentNotFound` rather than being ignored, and the truncation steer now names `path=`
  beside `kind=`, `scope=` and `maxResults=`. A fallback is never silent: the answer carries
  `NOTE path= declared no match - the whole solution was searched`, so a file-scoped answer and a
  solution-wide one are told apart. While the scoping holds, the Razor component declarations that
  `search_symbols` merges in are dropped rather than answered beside a one-file result. Covered by
  `BacklogClosureE2ETests.SearchSymbols_WithPath_AnswersOnlyTheDeclarationsThatFileHolds`,
  `BacklogClosureE2ETests.SearchSymbols_WithAPathThatDeclaresNoMatch_FallsBackToTheWholeSolution`
  and `BacklogClosureE2ETests.SearchSymbols_WithAPathNamingNoDocument_AnswersDocumentNotFound`.
  Closes `I387`.
- **`replace_symbol rename=true`** accepts a declaration whose NAME differs from the symbol id it is
  paired with, applying it as written instead of refusing the batch, so a member is renamed and
  rewritten in ONE compile-gated edit. It is opt-in because a silent rename would let a mis-paired
  batch land, which is what the `I381` pairing check exists to stop; references are not rewritten, so
  the gate rolls the edit back when a caller breaks, and `rename_symbol` is what makes them follow.
  The refusal's remedy now names both routes, and every rename a batch applied is reported on the
  short success line as `NOTE renamed: Add -> Append` - the flag is batch-wide, so a transposed pair
  the pairing check would otherwise have caught stays visible without `verbose=true`. Covered by
  `BacklogClosureE2ETests.ReplaceSymbol_WithRename_AppliesADeclarationWhoseNameDiffersFromItsSymbolId`.
  Closes `I390`.
- **`terse call` builds the advertised surface the way the stdio `tools/list` filter does**, so
  `workspace_status` answers `advertised=<n> tools <t> tokens` - and, with `verbose=true`, its
  `toolDescriptions`/`parameterDescriptions`/`schemaFrame`/`names` split - from the one-shot probe as
  well as from an MCP session. A tool-description edit is measurable in about three seconds instead
  of a ninety-second `build` plus `run_tests` cycle. `AdvertisedCost.Observe` is the shared entry
  point both paths record through. Covered by
  `InstallCommandE2ETests.Call_WorkspaceStatus_AnswersWhatTheAdvertisedSurfaceCostsWithoutAnMcpSession`.
  Closes `I388`.

### Fixed

- **A `NOT_RESOLVED` entry of a `get_symbol_source symbolIds=` batch now carries the nearest-name
  list that the singular path's `SymbolNotFound` remedy already computed and the batch dropped**, so
  a near-miss id costs one call instead of three. The generic `use search_symbols to find the id`
  remedy is still withheld, so an entry with no near miss adds nothing, and the `symbol '<id>' `
  prefix the batch line already carried in its own `NOT_RESOLVED <id>` header is dropped, so the
  entry is cheaper than it was before the nearest names arrived. Covered by
  `BacklogClosureE2ETests.GetSymbolSource_WhenABatchedIdNearlyMatches_NamesTheNearestIdsTheSingularPathWouldHave`
  and
  `BacklogClosureE2ETests.GetSymbolSource_WhenABatchedIdHasNoNearestName_KeepsTheGenericRemedyOutOfTheAnswer`.
  Closes `I386`.
- `DocsCoverageE2ETests.SkillTokenBudget` is raised from 25 500 to 25 800 tokens, for the three
  `SKILL.md` rows documenting `search_symbols path=`, `read_text tokens=true` and
  `replace_symbol rename=true`. Measured with the tool this release adds: `SKILL.md` costs 25 762
  tokens.
- The advertised-surface ceilings are raised for the same three parameter descriptions:
  `TokenBudgetE2ETests.AdvertisedPayloadBudget` from 27 150 to 27 450, the `MarkupProfileE2ETests`
  narrowed ceiling from 22 050 to 22 350 and the `ToolSettingsE2ETests` one from 22 700 to 22 980.
  Measured through the one-shot probe this release adds: `tools/list` costs 27 403 tokens over 88
  tools, against 27 141 before. The three descriptions were cut by 170 tokens after the first
  measurement rather than the ceiling being raised to fit them. `SkillTokenBudget` then went to
  25 850 for the two `SKILL.md` clauses naming the new `NOTE path= declared no match` and
  `NOTE renamed:` lines, which an agent has to be taught or it will not read them.


### Changed

- **Only violations the edit *introduces* block it.** The policy gate tallies findings before and
  after exactly as the compile gate tallies errors, so a pre-existing violation in a file never
  blocks a later clean edit to it, and `format`, `cleanup` and `doctor` are exempt because they
  rewrite mechanically rather than author code. A finding is keyed by rule, path and declaration and
  **not** by its measured value, so an edit that *improves* an already-violating member - complexity
  25 down to 20, still over the ceiling - is not reported as introducing it. The trade is deliberate:
  worsening an already-violating member is also not caught, which is the right way round, because
  falsely refusing a genuine improvement is the costlier error.
- **A `.terse.json` the policy parser could not use is reported on the edit itself.** Malformed JSON,
  an unknown rule key, a naming pattern that is not a valid regex and an unrecognised `action` each
  come back as a `WARNING` line naming what was ignored, instead of the rule silently disappearing.
- `chainedReferences` (`TERSE110`) ships **off by default**: without a semantic model a namespace
  qualification such as `Microsoft.CodeAnalysis.CSharp.SyntaxKind.X` is indistinguishable from a
  Law-of-Demeter violation, so enabling it by default would refuse correct code. Turn it on per
  project when the tree's conventions make it meaningful.
- `ERROR PolicyViolation` is a new `TerseErrorCode`. `EditOptions` gained `AllowPolicy`, and a
  response carrying a policy warning is never condensed to the one-line success form.


- **The `PreToolUse` guard no longer denies a whole batch because one command in it is replaced.**
  A compound `Bash` command that mixes commands the server answers (`git log`, `git status`,
  `dotnet build`, `cat Foo.cs`) with commands it does not (`git commit`, `echo`, `gh auth status`)
  is now **rewritten instead of refused**: the hook returns `hookSpecificOutput.updatedInput` with
  the replaced pipelines stripped out and **no `permissionDecision` at all**, so the remainder runs
  through the caller's normal permission evaluation, and `additionalContext` names what was stripped
  and the terse call that answers it. `git branch -a | head -40 && echo mid && git log --oneline -3
  && git remote -v` now runs as `git branch -a | head -40 && echo mid && git remote -v` instead of
  costing the whole turn. `GuardVerdict` gains a `Rewrite` member carrying the rewritten command;
  `Denied` stays `true` for a stripped batch, so a project's `.terse.json` stand-down still turns the
  whole thing back into a plain allow. The `TERSE_GUARD_LOG` line gains a `rewrite` field carrying
  the rewritten command, and its `denied` is now `false` for a stripped batch, so a rewrite can no
  longer be counted as a refusal by anything reading that log.
- **The rewrite is fenced to the shapes where it is provably sound**, and every other shape is
  denied whole exactly as before. A pipeline holding a replaced stage is dropped whole, so
  `git branch -a && git status --short | head -20` becomes `git branch -a` rather than leaving a
  dangling `head`, and a batch in which every command is replaced is still a plain denial. The
  fence refuses a rewrite when the command carries `||`, a background `&`, a subshell, a redirect,
  a command substitution, a `#` comment (which would otherwise **promote** commented-out text into
  an executed command), a shell keyword (`for`, `while`, `if`, `do`, `done`, …), any backslash
  escape - `\;`, `\&`, `\"`, `\`-newline, evaluated on the RAW command because `Masked` eats the
  backslash it would look for, while a Windows path such as `src\App\Notes.txt` is not an escape
  and still rewrites - or a **non-uniform separator run**. That last one covers both
  `A ; B && C`, where dropping `B` would re-parent `C`'s condition onto `A`, and a trailing `&&`
  before a newline (`npm test &&` / `npm publish`), where the separator sits between two commands
  that both survive and dropping it would publish on a failed test.
- Covered by `Guard_ForAStrippableBatch_RewritesItInsteadOfDenyingTheWholeCommand`,
  `Guard_ForAStrippableBatch_DropsTheWholePipelineHoldingTheDeniedStage`,
  `Guard_ForAStrippableBatchSeparatedBySemicolons_KeepsTheSeparator`,
  `Guard_ForAStrippableBatch_KeepsThePipesAndMarkersOfTheCommandsItLetsRun`,
  `Guard_ForAStrippableBatch_StillRewritesAWindowsPathThatIsNotAnEscape`,
  `Guard_ForAStrippableBatch_StillRewritesAcrossABlankLine`,
  `Guard_ForABatchWhoseEveryCommandIsReplaced_DeniesItWhole`,
  `Entry_ForAStrippableBatch_RecordsTheRewriteRatherThanAPlainDenial`,
  `Render_ForAStrippableBatch_EmitsUpdatedInputAndNoPermissionDecision`,
  `Render_ForACommandThatCannotBeSplit_StillEmitsADenyDecision` and
  `Guard_ForABatchWhoseShapeCannotBeRewrittenSoundly_DeniesItWhole` - a theory over thirteen unsound
  shapes, each traced to the concrete wrong rewrite it would otherwise produce, and observed failing
  6 of 6 with the fence neutralized.

## [0.50.0] - 2026-08-26

### Changed

- `replace_symbol` now refuses a `symbolIds=`/`declarations=` batch whose declaration name does not
  match the symbol its position pairs it with, from syntax, before anything is compiled - the way
  `add_member` already answers `NameTaken`. A mis-paired batch used to be decided only by the
  compiler, costing a `CompileRegression` rollback plus the whole re-sent payload; it now answers
  `ERROR InvalidArgument` naming the entry index and both names
  (`declarations[1]: declares 'PerEntryOnly', but the paired symbolId addresses 'Value'`). Covered by
  `ABatchWhoseDeclarationNameDoesNotMatchItsPairedSymbol_IsRefusedFromSyntax`.
- `get_file_outline` and `get_type_outline` now list at most **40 members per type** when neither
  `contains=` nor the new `all=true` is passed, and count the rest as
  `40 of 104 members - contains= or all=true`. A 100-member type used to return its whole member list
  and only then print the `narrow with contains=` steer - the steer arrived after the payload was
  paid. `all=true` restores the full list; the omission is always counted, so it is never silent. This is a
  **response-format change**: an unfiltered outline of a wide type now returns less than before, and a
  capped outline no longer also prints the `N members - narrow with contains=` steer, which would
  otherwise state a total the payload does not show.
  Covered by `GetFileOutline_OnAWideType_CapsTheMemberListAndCountsTheRest` against the new
  `WideSurface` fixture type.
- Every token-budget assertion - `TokenBudgetE2ETests`, the SKILL.md budget in `DocsCoverageE2ETests`,
  and both budget censuses in `ToolCensusE2ETests` - now prints the `terse call workspace_status`
  probe command in its failure message, so a blown budget names the ~3 s way to measure the next
  iteration instead of the ~90 s `build` + `run_tests` cycle. Covered by
  `TheBudgetProbeSteer_NamesAnAdvertisedToolAndAnAnswerThatReallyCarriesTheNumber`.
- `run_tests` and `rerun_failed` now carry the verdict of the build they ran, on the **same line** as
  the test verdict - `run_tests PASSED  passed=1 ... build=ok errors=0 warnings=0`. The
  definition-of-done requires reading the build result before the test result, which used to force a
  separate `build` call purely to see a verdict the test run had already produced. A run with
  `noBuild=true`, a run that produced no test results, and a run whose build failed carry nothing -
  the verdict is emitted only on positive proof that the build succeeded, never on the absence of a
  diagnostic. The build verdict is a
  suffix rather than the leading line the backlog row proposed, because a leading line would break the
  one-line success contract every other build/test tool holds to. Covered by
  `RunTests_WhenItBuilt_CarriesTheBuildVerdictOnTheSameLineAsTheTestVerdict`.

### Fixed

- `edit_text` with an `oldText` that **begins with a newline**, on a CRLF file, inserted a stray
  carriage return and shifted the replacement by one character: the bare `\n` matched the LF half of
  a CRLF pair, and the replacement - which adopts the file's own dominant ending - then re-added the
  `\r`. A leading-newline match is now extended back over the `\r` it split, so the span is a whole
  line ending and the file's other line endings are byte-identical afterwards. Covered in both
  directions by
  `EditText_WithAnOldTextThatBeginsWithANewline_LeavesEveryOtherLineEndingUntouched`, which runs over
  an LF file and a CRLF one.



## [0.49.0] - 2026-08-26

> **Response-format change (MAJOR under this project's rules; on 0.x the MINOR segment carries it).**
> Three refusals an agent could have parsed moved. `replace_symbol`, `replace_symbol_body` and
> `add_member` now end a `SymbolNotFound` or `AmbiguousSymbol` rejection that CARRIES A PAYLOAD with a
> `retryWith=` token line, where they used to end at the `remedy:`. `replace_symbol_body` on a target it
> cannot address no longer answers `the body did not parse` - it answers `replace_symbol_body cannot
> address 'X': it is a <kind>, and this tool edits a method, constructor, accessor or local function` -
> and a body that genuinely did not parse now carries the parser's message plus `at offset N of M`. And
> an explicitly passed `symbolId`/`symbolIds` now OUTRANKS the one a `retryWith` token holds, where it
> used to be ignored.

### Added

- **A rejection whose symbol id did not resolve now hands back a `retryWith` token**, the way a
  `CompileRegression` already did. `replace_symbol`, `replace_symbol_body` and `add_member` hold the
  rejected declarations behind the token on `SymbolNotFound` and `AmbiguousSymbol` too, and an
  explicitly passed `symbolId`/`symbolIds` now OUTRANKS the held one - so a batch refused for one
  mis-typed id is retried as the token plus the corrected ids instead of the whole payload again.
  Measured on the two rejections that produced the row: ~2 400 and ~1 500 characters of declarations
  no longer re-sent. A rejection carrying no payload mints nothing, so the eight-slot store is not
  churned by empty-argument probes. Locked by
  `ABatchRejectedForAnUnresolvableId_HoldsItsDeclarationsBehindARetryToken` and
  `AResolutionFailureCarryingNoPayload_MintsNoRetryToken`. (`I372`)
- `list_projects` takes `properties="IsTestProject,TargetFramework"`, printing each project's EVALUATED
  MSBuild value beside its name - so "which projects set X" is ONE call instead of one
  `project_properties` call per project, and a value that comes from `Directory.Build.props` is answered
  rather than missed. A property the project does not define reads `(unset)`, a project MSBuild cannot
  evaluate reads `UNEVALUATED`, and `properties=` beside `path=` is refused naming both. Locked by
  `ListProjects_WithProperties_PrintsTheEvaluatedValueBesideEachProject`,
  `ListProjects_WithProperties_AnswersEachProjectsOwnEvaluatedValue` (three projects, two different
  `IsPackable` values) and `ListProjects_WithBothPathAndProperties_RefusesInsteadOfAnsweringOneOfThem`.
  On this solution that is 1 call instead of 4; on a 148-project tree, 1 instead of 148. (`I375`)
- **The guard denies a bare `sleep`** - one not inside a `while`/`until`/`for` loop - naming the two
  alternatives that already exist: background work re-invokes you when it finishes, and ending the turn
  is free. Measured over one week: 156 bare sleeps declared 25 307 s and burned **7.0 h** of real wall
  clock, largest single 580 s. Only a segment whose COMMAND WORD is `sleep` or `Start-Sleep` counts, and
  the scan runs over the quote-masked command - so `docker run -d alpine sleep 3600`, `python sleep.py`,
  `timeout 30 sleep 5` and `git commit -m "...sleep..."` are untouched, and a command another row
  replaces keeps its own routing rather than losing it to this one. Locked by
  `Bash_WithABareSleep_IsDeniedBecauseWaitingIsNotWork`,
  `Bash_WithASleepInsideALoop_IsAllowedBecauseThatIsTheGuardedShape`,
  `Bash_MentioningSleepOnlyInsideQuotes_IsAllowed`,
  `Bash_WithSleepAsAFileOrAnArgument_IsAllowedBecauseOnlyTheCommandWordCounts` and
  `Bash_NamingSleepInAnArgumentOfAReplacedCommand_KeepsTheReplacementRouting`. (`I379`)
- **`SKILL.md`'s hard gate states the parallel-call rule as a first-class instruction**: independent
  calls go in ONE message, because several `tool_use` blocks in one message run concurrently and a
  serial call pays a p50 **6 097 ms** model gap before its tool even starts. Measured: 36 070 of 36 071
  tool-bearing assistant messages in one week issued exactly ONE call - the capability is 99.997%
  unspent. A cross-tool `RepeatSteer` nudge was implemented beside it and **reverted in the same run**:
  its landing site is chosen by call order, so it appended framing to three unrelated responses that
  other tests measure exactly. (`I376`)

### Changed

- **`replace_symbol_body` says WHICH of its two failures happened.** A target that has no body - a
  field, a property, a type - is refused by KIND (`'X' is a PropertyDeclaration, which has no body to
  replace`) naming `replace_symbol` and `edit_text force=true`; a body that genuinely did not parse now
  carries the parser's own message and `at offset N of M: ...`, which on a truncated body is the
  unbalanced brace. Both used to answer the same line, and the first read as a contradiction of what had
  just been sent. Locked by `ReplaceSymbolBody_OnAMemberWithNoBody_RefusesByKindInsteadOfBlamingTheBody`
  and `ReplaceSymbolBody_WithAnUnbalancedBrace_NamesTheOffsetTheParserStoppedAt`. (`I374`)
- **A guard denial of ONE segment of a compound command hands back the whole re-issue.** `Call this
  instead:` now names the tool call for every denied segment AND the allowed remainder to re-issue in
  `Bash`, instead of leaving the caller to split the command - which cost a full turn every time. A
  `git tag` listing also routes to `history tags=true` rather than to a bare `history`, which answers
  commits, not tags. The remainder is offered only when every operator in the command is `&&`: a
  pipeline's downstream stage is not a standalone command, and `||`'s branch is conditional. Locked by
  `Routing_ForACompoundCommandWithOneDeniedSegment_NamesTheAllowedRemainderToReIssue` and
  `Routing_ForACompoundCommandThatIsNotAllAnded_DoesNotOfferTheRemainderAsAStandaloneCommand`.
  (`I373`)
- **The shell-text denial is priced.** Its reason now carries what that class costs - 2 369 `Bash`
  calls and 18.1 h, 51.5% of all `Bash` wall time, at a 13.2% error rate - so the substitution is a cost
  decision rather than only a prohibition; and `SKILL.md` now requires every subagent spawn to carry the
  `changed_files` scope and a stated call ceiling, against a measured subagent p99 of 2 303 s and a max
  of 6 589 s. Locked by `Reason_ForABashTextRead_PricesTheShellTextClassItReplaces`. (`I380`)
- **`SKILL.md` and `CLAUDE.md` carry the verification ladder with its measured cost per rung** -
  `analyze` 7.0 s after every edit, a scoped `build` 13.0 s when the edit crosses a signature or a
  consumer, the affected project's tests once the slice compiles, and the whole-solution suite ONCE at
  the end (mean 85 s, p99 16 min). 48% of `run_tests` calls and 75% of `build` calls in one measured
  week were byte-identical repeats. (`I378`)
- **Four token budgets were raised deliberately, and this is the record of why.** `SKILL.md` 24 400 ->
  25 500, `tools/list` 26 900 -> 27 150, the markup-narrowed surface 21 780 -> 22 050 and the
  settings-narrowed surface 22 420 -> 22 700. The skill gained the parallel-call rule, the verification
  ladder, the `sleep` and compound-denial paragraphs and the subagent brief (`I376`, `I378`, `I379`,
  `I380`); the advertised payload gained the `list_projects properties=` and `retryWith` description
  text (`I372`, `I375`). Both were trimmed first - the descriptions twice - and the residual is the
  price of teaching four measured levers. The ceilings still ratchet: they are asserted, not advisory.




## [0.48.0] - 2026-08-26

> **Response-format change (MAJOR under this project's rules; on 0.x the MINOR segment carries it).**
> Three shapes an agent could have parsed moved. `search_text matchesOnly=true` is **refused** where it used
> to answer - an argument combination removed, and the reason is in the Changed section below.
> `edit_text edits=[...]` no longer interleaves refusals with applied files: a partly refused batch leads with
> what changed and lists `REFUSED <path>: <code> - <message>; remedy: …` underneath, so only a batch where
> NOTHING landed still opens with `ERROR`. `read_text headings=true` now honours `maxLines=`, so its summary
> can read `N/T sections truncated - narrow with maxLines= or maxLevel=` where it always read `N sections`,
> and a heading map longer than the `maxLines` default is now clipped rather than returned whole.

### Added

- `search_text` and `search_regex` take `countOnly=true`, which answers ONE line per file - the path and its
  match count, plus `q1=N` per query when `queries=` is passed - and no matched text at all, bounded by the
  same `maxResults` - locked by `SearchText_WithCountOnly_AnswersOneLinePerFileAndNoMatchedText` and
  `SearchText_WithCountOnlyAndSeveralQueries_TagsEachCount`. A presence check across a large tree now costs a
  count listing instead of the matching lines: the measured case answered "0 in README.md, 0 in NUGET_README.md, 2 in SKILL.md" for ~2 500 tokens of
  changelog prose. Refused beside `matchesOnly=`, `unique=` and `context=`, which have nothing to act on
  (`I340`).
- `read_text headings=true` takes `maxLevel=`, which lists the headings down to that level only - `maxLevel=2`
  answers a long changelog's `##` sections without their `###` children - and keeps the anchor GitHub assigns
  over the whole document, so a listed heading's `#slug` is still the real one. Refused without
  `headings=true` rather than silently ignored, which `ReadText_WithMaxLevelAndNoHeadings_RefusesRatherThanDroppingIt`
  and `ReadText_WithHeadingsAndMaxLevel_DropsTheDeeperHeadingsAndKeepsGitHubAnchors` lock (`I334`).
- `workspace_status verbose=true` reports the WHOLE advertised surface beside the narrowed one -
  `advertised=20 tools 6000 tokens of 88 tools 25857` - so the number that justifies a `--tools` profile, a
  markup narrowing or a `.terse.json` is derived from the running server instead of read out of a test
  constant (`I342`).

### Fixed

- `read_text headings=true` silently ignored `maxLines=`: `FileService.Outline` never read it, so a
  `maxLines: 30` on a 179-section changelog answered all 179. The heading map is now bounded and reports
  `N/T sections truncated - narrow with maxLines= or maxLevel=`, asserted by
  `ReadText_WithHeadingsAndMaxLines_TruncatesTheHeadingMapAndSaysSo` (`I334`).
- `get_symbol_source` on a type id ran the steer straight onto the last outline line, so the answer read
  `SymbolEditService.AddRoute  struct private  :835-835steer: get_symbol_source symbolId=...`. The steer is
  now on its own line, like every other steer in the surface (`I337`).
- `replace_symbol add=` compared `TextSpan`s **across documents** when checking whether the edit replaces the
  very type `add=` appends to, so a coincidental cross-file span match refused a valid multi-file batch. The
  document id is now compared alongside the span, and `fixtures/FixtureSolution` gained the `TwinAlpha`/
  `TwinBravo` pair - two files of identical layout whose declarations really do share a span - so the case can
  fail; `ReplaceSymbol_AddingToATypeWhoseSpanTwinIsReplacedInAnotherFile_IsNotRefused` is the regression test
  (`I338`).
- a malformed `edit_text edits=[...]` entry answered `JsonException ... BytePositionInLine: 2796` and the
  accepted parameter list, but never said WHICH entry was malformed, so a ~2 800-character batch had to be
  re-sent to find it. The quote now names the entry - `edits[1] is the entry that failed to bind (json path
  $[1].newText); byte 2796 of the 2812 characters of edits falls near: ...` - the same treatment
  `declarations[1]:` already gave `replace_symbol` (`I336`).
- a mixed-outcome `edit_text edits=[...]` batch opened with `ERROR` even when most entries landed, which reads
  as a failed call and invites a needless re-send of the whole payload. A partial batch now leads with the
  files that changed and renders each refusal underneath as
  `REFUSED <path>: <code> - <message>; remedy: <remedy>`; a batch where nothing landed keeps the bare `ERROR`
  first line (`I341`).
- an unrecognized `glob=` - the single largest error class in the measured week at 101 refusals - was answered
  only with the accepted-parameter list. The remedy now names the parameter that takes a glob on that tool and
  carries a copy-paste value: `this tool takes the glob in paths=, e.g. paths=["src/**/*.cs"]`. `find_files`,
  `search_text` and `search_regex` also gained `ToolExamples` entries, so any rejected call on them ends with
  a complete worked call (`I366`).
- `ShadowCopyAnalyzerLoader` fell back to mapping an analyzer assembly IN PLACE whenever the shadow copy was
  absent, and said nothing - the same silent shape as the `MSB3027` defect the shadow cache exists to prevent.
  The fallback is now recorded and `workspace_status verbose=true` carries a `shadow` self-check:
  `every analyzer assembly was loaded from the shadow cache`, or
  `N analyzer directory(ies) loaded IN PLACE, not from the shadow cache: <first three>` with the remedy
  (`I333`).
- `diff_text`'s description claimed `maxLines= caps it at 400 by default` while `MaxDiffLines` is **1000**.
  A tool description stating the wrong default is the confidently-wrong answer this repo refuses (`I365`).
- `ChildProcess` could answer with an EMPTY capture while reporting `Drained=false` - "the capture is
  incomplete" over nothing at all - when a detached grandchild inherited the pipe and a reader continuation
  had not been scheduled inside the drain grace. On the grace timeout the streams are now settled first:
  `QuietAsync` samples the captured length every 25 ms and returns as soon as it stops growing, bounded by the
  SAME `DrainGrace`, so nothing waits longer than before. The drain warning also names what was captured
  (`captured=N chars`), so an empty partial snapshot can never read as a quiet command. The settle has its
  OWN 250 ms budget, not a second `DrainGrace`, so the worst case on that already-failed path moves 2 s to
  2.25 s and the constant itself was not raised. Locked by
  `RunAsync_WhenADetachedGrandchildKeepsThePipeOpen_StillCapturesWhatTheChildAlreadyWroteWithoutASecondFullGrace`,
  which asserts the content AND a wall-clock ceiling (`I343`).
- `build`, `run_tests`, `rerun_failed`, `list_tests` and `clean` are refused UP FRONT when the loaded solution
  builds the assembly the server is running from - the `terse call` probe this repository's own hard gate
  names as evidence (b), which used to burn 42 s retrying `MSB3026` ten times and answer
  `this run produced no results`. The match is on a project's exact `OutputFilePath`, so an installed terse
  serving this solution and a fixture server serving `fixtures/FixtureSolution` are both unaffected. The
  refusal is **scoped to calls that really write that output**: `package_list` is not on this path at all, and
  `noBuild=true`, `dryRun=true`, a `project=` and a `configuration=` each scope the call away from it and are
  never refused - `OutputFilePath` is the loaded configuration's, so a `configuration=Release` build cannot be
  the one that overwrites a Debug-hosted server. The mirror case is stated rather than claimed: a probe run
  from `bin/Release` against a Debug-evaluated workspace is NOT detected. Covered by
  `Builds_WhenAProjectOutputIsTheRunningAssembly_SaysSoThroughASeparatorDifference` and
  `Refusal_WhenTheSolutionBuildsTheRunningAssembly_NamesMsb3026AndTheCopyToMake` (`I344`).




### Changed

- `search_text matchesOnly=true` is refused. A literal query's matched span is the query itself, so every
  record read back the text the caller passed: one measured 88-record enumeration carried ~1 100 tokens of
  zero information. `matchesOnly=` stays on `search_regex`, where the matched span varies, and
  `countOnly=true` answers the presence question it was being used for (`I339`).
- the token ceilings moved, deliberately and with their reason, for the two new parameters (`countOnly` on
  both search tools, `maxLevel` on `read_text`) and the SKILL rows that teach them: the advertised payload
  budget 26 490 -> 26 900 (measured 26 851 over 88 tools), the markup-narrowed budget 21 360 -> 21 780, the
  `.terse.json`-narrowed budget 22 200 -> 22 420 and the shipped-skill budget 24 100 -> 24 400 (measured
  24 365). The budgets exist to stop SILENT growth, not to forbid a measured one.
- `fixtures/FixtureSolution` gained `TwinAlpha.cs`, `TwinBravo.cs` and `headings.md`, so the fixture `.cs`
  count under `src/` moved 23 -> 25 and `BacklogClosureE2ETests.FindFiles_WithDepth_...` was updated with it.
- `list_tests` under Microsoft.Testing.Platform now names its classifier when it finds no test module: how
  many projects the `.csproj` text scan matched and the first five of them, plus the fact that `run_tests`
  selects by metadata reference instead, so the two can disagree on a solution whose test framework arrives
  through `Directory.Build.props` (`I346`, partial - the classifiers are not yet unified).



## [0.47.0] - 2026-08-26

### Changed

- **The build that `build`, a batched `run_tests` and a Microsoft.Testing.Platform `list_tests` run
  restores once per solution per server session, then skips the restore until something restore reads
  actually changes.** Those calls went through `dotnet build`, which restores on every invocation; on
  a solution whose tests are fast that dominated the call. Measured over `fixtures/SelectionSolution`,
  five runs each, comparing a call that restores against one that does not: **2 749 ms →
  2 050-2 198 ms**, about **550-700 ms**, against 421 ms for the tests themselves. From the second
  build of a session onward that saving applies to every call until an input moves. A `parallel=1`
  `run_tests` and a VSTest `list_tests` are unaffected - they never reach this build, and restore
  through `dotnet test` as before.
  The server records a stamp over everything restore reads: each project file, plus
  `Directory.Packages.props`, `Directory.Build.props`, `Directory.Build.targets`,
  `packages.lock.json`, `global.json` and `nuget.config` in **every** directory from each project up
  to the filesystem root - the walk MSBuild itself does, so a central package file that resolves from
  *above* the workspace root, as every fixture in this repository does, is covered. Any of those
  changing, appearing or disappearing restores again, and a solution where some project has no
  `obj/project.assets.json` always restores. The stamp lives in the server process, so the first
  build after a restart restores once. As a backstop, a build that fails naming `NETSDK1004`,
  `NETSDK1064`, `NU1100`, `NU1101`, `NU1102` or `project.assets.json` - and that was neither timed out
  nor stopped - is retried once **with** restore, and the reported `elapsedMs` covers both attempts;
  measured on a fixture with every `bin`/`obj` deleted, `run_tests` answered `PASSED` in 7 808 ms.
  The stamp is read with synchronous `File.GetLastWriteTimeUtc` probes, the metadata-probe exception
  to this repository's async rule, memoized so shared ancestor directories are walked once per call.
  Locked by `ChangedTestSelectionE2ETests.Build_OnceItHasRestoredInThisSession_SkipsTheRestoreOnTheNextBuild`,
  which asserts the first build carries no `--no-restore` and the second does, plus
  `DotnetRunnerTests.RestoreIsStale_BeforeThisServerHasRestored_IsTrueEvenWithTheAssetsInPlace`,
  `DotnetRunnerTests.RestoreIsStale_WithoutAnAssetsFile_IsTrue`,
  `DotnetRunnerTests.RestoreInputStamp_MovesWhenAnythingRestoreReadsChanges_IncludingBetweenTheProjectAndTheRoot`,
  `DotnetRunnerTests.FailedForMissingAssets_OnlyWhenAFailedBuildSaysThePackagesAreNotThere` and
  `DotnetRunnerTests.BuildArguments_SkipTheImplicitRestore_UnlessTheRetryAsksForIt`.

## [0.46.0] - 2026-08-25

### Changed

- **`run_tests` over a solution now executes tests the way an IDE does: the solution is built once,
  then each test assembly is run directly, one process per project, concurrently.** Until now a bare
  `run_tests` handed the whole solution to a single `dotnet test`, which re-enters MSBuild and hosts
  VSTest. Rider does neither: it builds once and launches one runner **per assembly**, N at a time.
  That is now the shape here — the solution is built once, and each test project is invoked as
  `dotnet <assembly>.dll -trx <slot>/results.trx -noLogo -reporter quiet`, with no MSBuild
  evaluation and no VSTest host per project. Measured over five alternating pairs on
  `fixtures/SelectionSolution` (two test projects), every pair favouring the new path:
  **5 333 ms → 3 283 ms, 38 % faster**. The saving is per test project and lands on runner overhead,
  so a solution whose wall clock is dominated by one long suite sees it only at the margin: this
  repository's own 2 241 tests measured 484 s against a 455-598 s range for the old path, because its
  E2E project spends 1 438 s of child-process work inside a 480 s wall whatever runs it.
  Direct execution is used only where it can be proven correct: the project must reference the
  xunit.v3 in-process runner and its built assembly must exist on disk. Anything else keeps
  `dotnet test`, and the expansion itself is refused — leaving exactly today's single solution-wide
  invocation — for `parallel=1`, for a filtered run (`test=`/`filter=`), for `runSettings=`, for
  `changed=true` when it selected its own projects, for a solution with fewer than two test projects,
  for a runner that is not VSTest-reported, when any project of the solution failed to load (a
  classification drawn from an incomplete solution could silently run fewer tests than `dotnet test`
  would), and whenever `configuration`, `targetFramework` or `properties` is passed, because an
  assembly path read from the loaded workspace would then point at the wrong build. A multi-targeted
  test project, and a workspace loaded with `targetFramework=`, both fall back to `dotnet test` for
  that project, so a single framework's assembly is never run where every framework was asked for. Test projects are classified by `TestScope`, the same metadata-reference
  classifier `changed=true` already selects with.
  **Response format changed:** `timeoutSeconds` is now the budget for **each** test project of a
  solution run rather than for the whole run, and a `verbose=true` run reports every command it
  invoked, joined by ` && `, where a merged batch previously reported none at all. The directly
  executed path carries no `--blame-hang` data collector, so a run stopped there cannot name the test
  that was still running; the tool and parameter descriptions now say so, and the `dotnet test` path
  is unchanged.
  Locked by `ChangedTestSelectionE2ETests.RunTests_OverASolution_RunsEachTestProjectAsItsOwnInvocationInsteadOfOneSolutionWideRun`,
  which asserts both directions against the two-test-project `SelectionSolution` fixture, plus
  `DotnetRunnerTests.Expandable_OnAPlainSolutionRun_IsTrueSoItsTestProjectsRunAsSeparateConcurrentInvocations`,
  `DotnetRunnerTests.Builds_WhenASolutionWasExpanded_IsThatOneSolutionRatherThanEveryProjectItExpandedTo`,
  `DotnetRunnerTests.Merge_KeepsBothCommands_SoAConcurrentBatchStillReportsEveryInvocationItRan`,
  `DotnetRunnerTests.Arguments_ForADirectExpansion_RunTheBuiltTestAssemblyItselfWithATrxUnderTheSlot`,
  `DotnetRunnerTests.Arguments_WhenTheRunIsNotADirectExpansion_StaysOnDotnetTestEvenForAnAssemblyPath`,
  `TestScopeTests.TestProjectsOf_WhenOneProjectFileIsLoadedOncePerTargetFramework_FallsBackToTheProjectRatherThanOneFrameworksAssembly`,
  `TestScopeTests.TestProjectsOf_WithoutDirectExecution_NamesTheProjectFileEvenWhenTheAssemblyIsRunnable` and
  `ChangedTestBoundTests.CrowdedNote_NamesHowManyProjectsWereReachedAndTheBoundItPassed`.

## [0.45.0] - 2026-08-25

### Added

- **A project can shrink the advertised tool surface with a `.terse.json` at its root**, found by
  walking up from the directory the server runs in and never above the repository root. Under
  `tools`, `groups` takes a family name and `names` takes a single tool, each mapped to `true` or
  `false`: `{"tools":{"groups":{"xaml":false,"razor":false},"names":{"search_regex":false}}}` drops
  24 tools and takes a `tools/list` budgeted at **26 490 tokens over 88 tools** to a measured
  **22 097 over 64**. The twelve groups - `analysis` `build` `edit` `file` `git` `navigation`
  `project` `razor` `refactor` `resx` `workspace` `xaml` - are discovered from the
  `[McpServerToolType]` classes rather than a hand-maintained list, so a tool added later is grouped
  by construction, and `ToolCensusE2ETests.EveryAdvertisedTool_BelongsToExactlyOneToolGroup` fails if
  one ever is not. A `names` entry outranks its group, an explicit `true` outranks both the
  markup-derived narrowing and `--tools core`, an unknown or non-boolean key is named on stderr and
  in `workspace_status` instead of being dropped, an unreadable file advertises everything, and a
  hidden tool still answers when called by name. The server reads the file once at startup, so a
  change to it takes effect on the next restart - the guard, which runs as its own process, picks it
  up on the next call. With no file the surface is exactly what it was.
  Locked by `ToolSettingsTests`, `ToolGroupsTests` and
  `ToolSettingsE2ETests.ToolsList_WithASettingsFile_CostsMeasurablyLessThanTheWholeSurface`.
- **The `PreToolUse` guard follows that file.** A built-in is allowed again when **every** terse tool
  its denial names is disabled by the project - `Read` on a `.xaml` with `xaml` and `file` both off,
  `dotnet build` with `build` off - because denying a command whose replacement the project removed
  leaves the agent with neither. Disabling one family alone still denies while another tool serves
  that file, since `read_text` answers a `.xaml` whatever the `xaml_*` tools do. The replacement set
  is carried as its own `GuardVerdict.Replaces` clause and matched on word boundaries, so `clean`
  never matches inside `cleanup` and a directory named `build` cannot change a verdict, and the
  `TERSE_GUARD_LOG` line gains `standDown` so a stood-down call is not recorded as one nothing
  replaces. A shell text command is matched against the tools that replace **what it does**, not
  against the readers: `grep`, `rg`, `awk`, `findstr` and `wc` against the search tools, `ls`, `find`,
  `fd`, `dir` and `tree` against `find_files`, an in-place `sed -i` against the compile-gated
  editors, and `cat`, `head`, `tail` and `type` against the readers - so hiding the four read tools
  can no longer stand the guard down for a shell `grep`. Both directions are
  covered by `ToolGuardTests.Inspect_WithEveryReplacementDisabledByTheProject_AllowsTheBuiltIn` and
  `ToolGuardTests.Inspect_WithOnlyTheMarkupFamilyDisabled_StillDeniesBecauseAnotherToolStillServesIt`,
  and the command routing by
  `ToolGuardTests.Inspect_WithOnlyTheReadingToolsDisabled_AllowsCatAndStillDeniesGrepAndLs` and
  `ToolGuardTests.Inspect_WithTheSearchingToolsDisabled_StillDeniesAnInPlaceSedBecauseTheEditToolsServeIt`.

### Changed
- **`workspace_status`'s `tools=` note now carries every narrowing at once and never states a count
  it cannot prove.** A settings file used to *replace* the `--tools core` and markup notes; it now
  appends to them, `every other tool still answers when called by name` is emitted once rather than
  per clause, and the `tools=core` clause drops its `N advertised` figure whenever a `.terse.json`
  is also in force - measured, that figure said 21 while `tools/list` returned 22. Locked by
  `ToolProfileTests.Describe_ForASettingsFileBesideTheCoreProfile_DropsTheCountItCannotProveAndSaysItOnce`.
- One token ratchet moved: `SKILL.md` 23 640 -> 24 100 (**measured 23 995**), for the working rule
  that teaches `.terse.json`, the twelve group names, the once-at-startup read and the fact that a
  hidden tool still answers when called by name. A skill that does not teach a capability is a
  capability no agent uses.


## [0.44.0] - 2026-08-24

**Response formats changed.** `get_symbol_source` on a **type** id that has one declaring reference
and whose rendered source - the declaration *plus* its doc comment - is at most four lines and 200
characters now answers that source instead of `get_type_outline`'s member list plus the
`steer: get_symbol_source symbolId=<Type>.Member ...` line. A partial type, a documented one-liner
and a four-line type with long lines all keep the outline and the steer, unchanged.
`unload_workspace` and `workspace_status` no longer count - or name under `verbose=true` - an
analyzer or source-generator assembly this process mapped from **outside** the workspace root, so
the `still mapped into this server process` WARNING and the `mapped=` counter now cover only the
files an external build of that solution can rewrite. `read_text section=` and `edit_text section=`
now end a section at the next heading of its own level even when it has more than one subsection,
which previously read to the end of the file.

### Added

- **`replace_symbol addTo=` accepts a comma-separated list**, paired positionally with `add=`, so a
  batch whose helpers belong in *different* containing types lands as one compile-gated edit:
  `add=[a, b] addTo="Alpha,Beta"` puts `a` in `Alpha` and `b` in `Beta`. A single name still takes
  every entry, and any other count is refused naming both counts rather than routing part of the
  batch. Before this, `addTo=` named exactly one container, so a multi-container batch had to fall
  back to one `add_member` call per type — measured at 2 extra round trips in one session.
  `CompileGateE2ETests.AddTo_WithOneContainerPerAddEntry_LandsEachHelperInItsOwnType` and
  `CompileGateE2ETests.AddTo_WithADifferentNumberOfContainersThanAddEntries_RefusesNamingBothCounts`
  lock both directions.

### Changed

- **`usings=` is now named in the opening sentence of `replace_symbol_body`, `replace_symbol` and
  `add_member`.** It was documented in the parameter and in the third-to-eighth sentence of the tool
  description, which a long session does not re-read, so a `CompileRegression` whose only error was a
  missing import still cost three round trips — the rejection, the retry and the held payload — three
  times in one session. `SKILL.md` says the same thing in the same place.

- **`get_symbol_source` on a type whose rendered source is 4 lines or fewer answers that source, not
  the outline plus a steer.** Withholding a one-line `public sealed record Order(string Symbol,
  decimal Volume);` behind a 110-character `steer: … verbose=true for the whole type` cost a second
  call and saved nothing — measured at 3 wasted calls in one session, on `FileService.FileWrite`,
  `PendingWrite` and `RowCut`. The measure is what the response actually carries — the declaration
  **plus its leading doc comment**, since `get_symbol_source` emits `ToFullString()` — so a one-line
  `record` carrying a five-line `///` block keeps the outline rather than costing more than the steer
  it would have replaced. There is a second gate on **characters** (200), so a 4-line type with very
  long lines cannot slip through the line count, and a **partial** type always keeps the outline.
  Anything longer keeps the outline and the steer, which is the whole point on a 200-line class.
  `SteersAndRemediesE2ETests.GetSymbolSource_OnATypeShorterThanItsOwnSteer_AnswersTheDeclarationInstead`
  covers all four shapes against `Order`, `Tag`, the documented `Money` and the wide-lined `Wide`
  added to the fixture, and
  `TokenBudgetE2ETests.GetSymbolSource_OnACompactType_CostsLessThanTheSteerItReplaces` budgets the
  **widest** compact shape.



### Fixed

- **`read_text section=` and `edit_text section=` no longer run to the end of the file** when the
  addressed section has more than one subsection. `DocumentOutline.Close` walked the heading list
  backwards and stopped at the first already-closed sibling, so a `## [Unreleased]` carrying
  `### Added` and `### Fixed` was never given an end line and read to the character cap — measured at
  531 lines and ~13 000 tokens for a 120-line section of this repo's own `CHANGELOG.md`. The walk is
  now an explicit stack of open headings, which is also O(n) rather than O(n²) over a file with many
  headings. `DocumentOutlineTests.Headings_ForASectionWithMoreThanOneChild_StillEndsItAtTheNextSectionOfItsOwnLevel`
  and `FileToolsE2ETests.ReadText_ForASectionWithMoreThanOneSubsection_StopsAtTheNextSectionOfItsOwnLevel`
  lock it; the fenced-block path is asserted by the same fixture, which carries a fence holding a
  line that looks like a heading.

- **`unload_workspace` and `workspace_status` no longer count an analyzer mapped from outside the
  workspace root.** On this repository's own machine `unload_workspace` deterministically warned that
  `Microsoft.CodeAnalysis.Analyzers.dll` and `Microsoft.CodeAnalysis.CSharp.Analyzers.dll` — from the
  **NuGet global-packages cache**, not from any project's `bin/` — were still mapped, and told the
  user to restart the server. The warning exists to predict `MSB3027`, which only a build *writing*
  the file can raise, and no build writes into the package cache. `MappedAnalyzers.Of` now takes the
  workspace root and reports only references inside it, which is exactly the set an external build of
  that solution can rewrite. The `still locked` NOTE that claimed analyzers were "mapped from a shadow
  copy under the temp directory and never from a project's own output" was measured to be false — a
  shadow copy that cannot be made falls back to mapping the file in place — and now says so instead of
  ruling the set out. `ShadowCopyAnalyzerLoaderTests.MappedAnalyzers_ReportsAReferenceInsideTheRootAndNeverOneOutsideIt`
  reproduces it in-process and locks the fix, asserting the predicate in both directions against an
  analyzer reference to an assembly already mapped at its original path; the pre-existing test could
  not fail, because it ran the analyzers of one project only and that project references no analyzer
  package.



## [0.43.0] - 2026-08-24

**Response formats changed.** A whole-file `read_text` of a markdown file now ends with a
`sections=N - address one with read_text or edit_text section="…"` steer naming the headings it
covered. `changed_files` gains a `tracked=N untracked=N` line when a listing carries both kinds and
ends with the `next: diff_symbols …` call for the tracked half. `run_tests` prints `elapsedMs=` on a
green run, and `concurrency=<summed/wall>x` when the run spanned more than one project. A failed
`build` and a `run_tests` that produced no results now echo the resolved child command line.

### Added

- **`find_files root=<absolute directory>`** lists any directory instead of the workspace — an
  analyzer cache, a temp folder, a sibling repository — tagged `outside-workspace`, with full paths on
  its `paths=[…]` line. `search_text`, `search_regex`, `changed_files`, `diff_text` and `history`
  already took one; `find_files` was the last listing tool that forced a shell `ls`. It is refused
  beside `tracked=true`, which needs a repository this tool did not load. Closes **I294**.
  `FindFiles_WithAnAbsoluteRoot_ListsThatDirectoryAndSaysItIsOutsideTheWorkspace`,
  `FindFiles_WithARootThatDoesNotExist_SaysSoInsteadOfAnsweringZero` and
  `FindFiles_WithRootAndTracked_IsRefusedRatherThanListingWithoutTheFilter`.
- **Brace expansion in every glob.** `**/*.{md,yml}`, `{src,tests}/**/*.cs` and nested alternatives
  now match the alternatives they name, in `find_files`, `search_text`/`search_regex` `glob=` and
  `exclude=`, `changed_files exclude=` and every `path=` scope `analyze`, `format`, `cleanup` and
  `gate` accept. The refusal that stood in for it was **78 refusals in one week — 51 % of every
  `InvalidArgument` the surface returned** — and it is gone; an unclosed brace is a literal rather
  than a swallowed glob. Closes **I316**.
  `Compile_ForABraceExpansion_MatchesEveryAlternativeAndNothingElse`,
  `Compile_ForANestedBraceExpansion_MatchesEveryLeafAlternative`,
  `Compile_ForAnUnclosedBrace_TreatsItAsALiteralRatherThanSwallowingTheGlob`,
  `Compile_ForABraceAlternativeCarryingASeparator_StillAnchorsOnThePath` and
  `EveryGlobTakingTool_ExpandsABraceExpansionIntoItsAlternatives`.
- **`analyze paths=[…]`** analyzes up to 10 files, directories or globs in one pass, so the
  end-of-task per-file sweep is one call rather than N. An entry carrying a comma or a brace is
  refused by name rather than mis-scoped, and a rooted entry is made workspace-relative. Closes
  **I318**. `Analyze_WithPaths_CoversEveryNamedFileInOnePass` and
  `Analyze_WithAPathsEntryCarryingAComma_IsRefusedRatherThanMisScoped`.
- **`edit_text rows=[{row,newText}, …]`** moves up to 25 markdown table rows into `toPath=` as one
  write per file. Closing a backlog cost one call per row — **8 in one release**; it now costs one.
  A row identifier matching nothing refuses the whole batch, so a partial move cannot happen. Closes
  **I297**. `EditText_WithRowsAndToPath_MovesEveryRowInOneCall` and
  `EditText_WithRowsAndAnIdentifierThatMatchesNothing_MovesNothingAtAll`.
- **`changed_files staged=true` and `untracked=false`.** The guard denied the whole
  `git diff --cached` family — **33 denials in one week** — while no tool answered the index; it does
  now, and `git diff --cached` is routed to it by name. `untracked=false` is
  `git status --untracked-files=no`, which `exclude=` only approximated. Closes **I314**.
  `ChangedFiles_WithStaged_AnswersTheIndexRatherThanTheWorkingTree`,
  `ChangedFiles_WithUntrackedFalse_DropsTheFilesGitDoesNotTrack` and
  `Guard_ForAStagedDiff_NamesChangedFilesStaged`.
- **`write_text force=true` writes an absolute path outside every workspace root**, tagged
  `outside-workspace` and never compile-gated, because no project of the workspace compiles it. A
  seven-line scratch probe cost **3 refused calls** and ended inside the repository, because
  `write_text` answered `OutOfWorkspace` and the guard denied every built-in on the same path — the
  one case where the gate had no legal path at all. The read half already worked. Closes **I310**.
  `WriteText_WithForceAndAnAbsolutePathOutsideEveryRoot_WritesItAndSaysSo`.
- **`add_member` refuses a duplicate member from syntax, before anything is compiled.** A declaration
  whose name and parameter list a type already has answered `CompileRegression` after a full compile
  round trip — **3 times in one release**, each costing the whole ~4 000-character declaration. It now
  answers `ERROR NameTaken` naming the declaration and its line; an overload whose parameter list
  differs still lands. Closes **I295**.
  `AddMember_WhenTheTypeAlreadyDeclaresThatSignature_IsRefusedBeforeAnythingIsCompiled` and
  `AddMember_WithAnOverloadNoExistingMemberDeclares_StillLands`.
- **`workspace_status verbose=true` reports memory.** `WorkingSet64` occurred once in the whole
  source, in `Doctor`, so "how much is terse holding" had no answer that did not breach the gate —
  measured at **8 live servers holding 5.87 GB** on one machine. The `memory` self-check now names
  what this server holds and what every live terse server holds together, and fails above 8 GB with
  the unload remedy. Closes **I322**.
  `WorkspaceStatus_Verbose_ReportsHowMuchMemoryTheLiveServersHold`.

### Changed

- **The guard reads a compound command by segment, not by substring.** `Segments` split on `&&`,
  `||`, `|` and `;` inside quoted arguments, so a PowerShell `-match 'msbuild|dotnet'` was read as a
  command called `msbuild` and denied — one false deny out of a budget Claude Code caps at 3
  consecutive. Splitting is now quote-aware, and a denial of one segment of a compound says **`NO part
  of the command ran`**, because `git add … && git commit … && git show --stat HEAD` was denied whole
  while the reason named only the last segment's replacement. Closes **I315** and **I327**.
  `Guard_ForADriverNameInsideAQuotedArgument_DoesNotTreatItAsTheCommand`,
  `Guard_ForACompoundCommandWhoseLastSegmentIsReplaced_SaysNoPartOfItRan` and
  `Guard_ForASingleReplacedCommand_DoesNotClaimItWasPartOfACompound`.
- **A whole markdown read ends with its section map.** `edit_text section=` was used on **1.6 % of
  2 795 `edit_text` calls** while **391 of 751 adjacent read→edit pairs targeted a `.md` file**, at
  ~1 608 tokens per read — and the anchors those reads existed to compose produced **29
  `oldText matched 0 times` rejections**. A `.md` read with no `headings=`, `section=`, `columns=` or
  line range now ends `sections=N - address one with … section="…"`, naming up to six of them. Closes
  **I317**. `ReadText_OnAWholeMarkdownFile_NamesTheSectionsThatAddressItInsteadOfAnAnchor`.
- **`changed_files` counts the two halves and hands over the diff call.** A listing carrying tracked
  and untracked changes now says `tracked=N untracked=N`, so a capped listing can never read as
  though the tracked half was all of it, and a listing with tracked changes ends with the exact
  `next: diff_symbols …` call for them — `diff_text` answered **295 of 340 calls with a `maxLines=`
  continuation** while `diff_symbols`, the tool the skill puts ahead of it, was called 30 times.
  Closes **I300** and **I325**.
  `ChangedFiles_WithATrackedModification_EndsWithTheDiffSymbolsCallForIt`.
- **`build` and `run_tests` show the command they ran.** Diagnosing an MTP run that answered
  `Zero tests ran / Exit code: 5` meant reading `DotnetRunner.Arguments` in source and then four
  `Bash` probes of the test application's own `--help`, because the response said only that the child
  refused — never with what. The resolved child command line is now echoed unconditionally on a run
  that produced no results and on a failed build, and under `verbose=true` otherwise. Closes **I306**.
- **A run the Microsoft.Testing.Platform runner aborted keeps its deadline steer.** terse passes
  `--timeout` 15 s inside its own, so the runner ends the session first, `TimedOut` is false and
  `HangSequence` is VSTest-only: the `remedy: raise timeoutSeconds` never fired on exactly the run
  where it matters. It is now derived from evidence — the elapsed time reaching the window terse
  itself passed — rather than from the process flag. Closes **I307**.
- **`run_tests` reports concurrency.** `durationMs` is summed test time and `elapsedMs` is wall, so a
  parallelism change reads as a regression: the E2E collection split raised summed time from 1 402 s
  to 1 608 s while cutting wall from 576.7 s to 476.9 s, and answering "did that get faster" needed
  the CI `.trx` and a hand-written scheduler analysis. A run spanning more than one project now
  carries `concurrency=<summed/wall>x`, and the detailed report names the slowest test when it is
  under 2x. A single-project green run is unchanged apart from `elapsedMs=`. Closes **I311**.
- **The Microsoft.Testing.Platform probe stops re-walking the tree.** `TestReporterProbe` re-read
  `global.json` on every `run_tests`, `list_tests` and `rerun_failed`; that answer is now memoized per
  `global.json` and invalidated by its own last-write time, so a VSTest repository — every call in
  this one — pays the walk once. The `.csproj` half is deliberately not cached: invalidating it needs
  the walk it would avoid. Closes **I303** as shipped in part, with that reason recorded.
- **`list_tests` under that runner executes only the projects its target contains.**
  `TestReporterProbe.Projects` walked every `*.csproj` under the workspace root capped at 200, so a
  `samples/Foo.Tests.csproj` outside the solution could be listed as though it were part of it. A
  solution target now resolves its own project list through `SolutionFile`. Closes **I313**.
- **A guard test that goes red because of a stray file says which file.** Five tests assert behaviour
  "outside a .NET tree" from a sandbox under `%TEMP%`, so a `.csproj` left anywhere above it by
  another session turned them red with no hint — roughly **40 minutes** of one run. The failure
  message now names the marker `IsDotNetTree` actually found and where. Closes **I298**.
- `TokenBudgetE2ETests`' advertised-payload budget is raised from 25 900 to **26 450** and
  `MarkupProfileE2ETests`' narrowed-surface budget from 20 740 to **21 330**, for the five new
  parameters — `find_files root`, `changed_files staged` and `untracked`, `analyze paths`,
  `edit_text rows` — measured at ~110 tokens each after every description this release touched was
  trimmed back. Against this repository's own break-even, a parameter that removes a measured shell
  fallback clears it several times over. `DocsCoverageE2ETests.SkillTokenBudget` is raised from
  22 700 to **23 450** for the eleven behaviours `SKILL.md` now teaches - a skill that does not
  describe a shipped tool is worse than no skill, because the agent acts on the old contract.
- **`RepeatQueryLatencyE2ETests` asserts the median of the settled calls, not every one of them.**
  The old oracle forbade something the server documents: an idle workspace, or any workspace once the
  heap passes 2 GB, gives its compilations back, and the next semantic call re-realizes what it needs.
  On the four-vCPU windows runner that produced `5074, 2719, 16, 68, 4488, 16` - one re-realization in
  the middle of six calls - and turned CI red on `1f8055a` while the caching it exists to prove was
  working. The median still fails outright if repeats are genuinely uncached.


### Fixed

- **The SDK terse binds to is the one `global.json` selects, not the newest one installed.**
  `MsBuildBootstrap.Best` sorted MSBuildLocator's candidates by version and took the highest, which
  threw away the ordering the locator had already computed: it yields the `global.json`-resolved SDK
  **first** and the rest newest-first. On a machine carrying a newer feature band than the repository
  pins, terse therefore loaded MSBuild from the wrong SDK, exported its `MSBUILD_EXE_PATH` to every
  child process, and ran the IDE analyzers of a Roslyn ahead of the one this build references — the
  condition `doctor` reports as `FAIL roslyn` (`I217`). It now takes the first candidate whose major
  matches the running runtime, which is the pinned SDK whenever one resolves, and falls back to the
  previous choice when none does. `MsBuildBootstrapTests` covers the ordering rule directly.
  This is what turned the ubuntu CI leg red when the `ubuntu-24.04` image rolled from `20260810.271`
  to `20260816.277` and added SDK `10.0.400` beside the pinned `10.0.3xx`.
- **`fixtures/FixtureSolution` carries its own `global.json`.** `TerseTempSolution` copies that
  fixture into `%TEMP%`, where nothing above it pins an SDK, so an E2E assertion on analyzer output
  floated to whatever SDK the machine happened to have newest. `FixtureSdkPinTests` asserts the
  fixture pins the same band as the repository root, so the two cannot drift apart.

### Added

- **`list_tests` answers under the Microsoft.Testing.Platform runner.** The SDK launches the test
  application with `--server dotnettestcli` and MTP's `TerminalOutputDevice` discards `--list-tests`
  in server mode (dotnet/sdk#49754), so the tool used to refuse with `ERROR UnsupportedRunner`. It
  now builds the target, resolves each test project's `TargetPath` with `dotnet msbuild
  -getProperty:TargetPath` — an evaluation, so it is correct on an incremental build that recompiled
  nothing — and runs each test module directly with `--list-tests`, parsing the names it already knew
  how to parse. Closes **I302**. `TestingPlatformE2ETests.ListTests_UnderTheTestingPlatformRunner_ListsTheNamesByRunningTheTestModuleItself`
  and `ListTests_UnderTheTestingPlatformRunnerWithContains_KeepsOnlyTheMatchingNames` assert the names
  and the filter.

### Changed

- **The E2E suite serializes per fixture instead of globally.** Every class that spawns a build shared
  one `TerseServerCollection`, which made those 775 tests a **551 s serial critical path** — measured
  from the CI `.trx` of run 32352033133, where the whole E2E leg was 723 s and 41 % of it ran with
  exactly one test in flight. `BuildWarningsE2ETests` (`WarningSolution`) and `TestingPlatformE2ETests`
  (`MtpSolution`) build fixtures no other class touches, so they now have their own collections;
  `HangReportE2ETests` stays put because `BacklogClosureE2ETests` uses `HangSolution` too.
  `E2ECollectionCensusTests` enforces the real invariant instead of one collection name — a fixture
  used by more than one class keeps every builder of it in `TerseServerCollection`, and it discovers
  both sides from the E2E sources. Measured locally: **576.7 s → 476.9 s**, 960 tests green.
- **The lane count stays at the xUnit default**, and raising it is now a *refuted* approach rather than
  an untried one. 53 % of the CI leg's wall sat pinned at exactly 4 concurrent tests on a 4-vCPU
  runner, so `maxParallelThreads: "1.5x"` looked free — it is not. Measured on CI run 32369954276 it
  made the leg **slower**: E2E 723 s → 773 s and the unit assembly, which `dotnet test` runs beside it,
  305 s → 482 s. A lane is not an idle wait on a child process: it starts a `terse` server whose Roslyn
  solution load is CPU- and memory-bound, so extra lanes starve the work already running. A 32-core
  development box cannot show this, because there the serial collection is the whole critical path.


## [0.42.0] - 2026-08-20

### Added

- **`run_tests` and `rerun_failed` drive the Microsoft.Testing.Platform runner.** A repository whose
  `global.json` carries `"test": { "runner": "Microsoft.Testing.Platform" }` is detected on every run,
  and the invocation is rebuilt for that host: the project is addressed with `--project` / `--solution`
  instead of a positional path, the report is asked for after the `--` separator with
  `--report-xunit-trx` (xunit.v3) or `--report-trx` (any project referencing
  `Microsoft.Testing.Extensions.TrxReport`), the hang window becomes `--timeout <n>s`, and
  `--ignore-exit-code 8` keeps a zero-test run a terse warning rather than a runner failure. Every
  VSTest-only argument that the platform rejects — `--logger trx`, `-nodeReuse:false`, `--nologo`,
  `--blame-hang-timeout`, `--blame-hang-dump-type` — is dropped on that path. Before this, every such
  run answered `Zero tests ran` / `Exit code: 5`, because the platform host forwards an argument it
  does not recognise straight to the test application, which then refuses the whole session.
  `RunTests_OnATestingPlatformSolution_ReportsTheCountersAndThenRerunsOnlyTheFailure` covers it
  against the new `fixtures/MtpSolution`, and
  `RunTests_OnATestingPlatformSolutionWhereTheSelectorMatchesNothing_IsAWarningRatherThanAGreenRun`
  pins that a zero-test run stays a warning rather than becoming a green one.
- **`test=` and `rerun_failed` select by name under that runner too.** xunit.v3 does not accept the
  VSTest `--filter` syntax before 4.0.0, so terse's own `FullyQualifiedName=` / `FullyQualifiedName~`
  selection is translated to `--filter-method`, which both 3.x and 4.x accept: an exact name lands
  verbatim, a `~` selection is wildcarded at both ends, several are OR'd under one switch, and an
  expression that is not a name is forwarded unchanged rather than mistranslated.

### Fixed

- **`write_text` creating a `.cs` file in a subdirectory wrote it to the project root.** Roslyn's
  `MSBuildWorkspace` recomputes an added document's path on disk from its `Name` and `Folders`,
  ignoring the `filePath` the caller set — so `src/Core/Alpha/Introduced.cs` was reported as written
  and landed as `src/Core/Introduced.cs`, with the nested path never created at all.
  `move_type_to_file` had the same defect: a type moved out of `Views/ShellView.xaml.cs` was reported
  at `Views/ShellView.cs` and written to the project root. All three add-document call sites now go
  through `DocumentPlacement`, which derives `Name`, `Folders` and `filePath` from one path together.
  `WriteText_CreatingACSharpFileInASubdirectory_LandsItThereRatherThanInTheProjectRoot` and
  `MoveTypeToFile_WhenTheSiblingLivesInASubdirectory_WritesTheNewFileBesideIt` were observed failing
  first, and the former also asserts the `.csproj` stays byte-identical.
- **`list_tests` no longer answers `0 tests` under the Microsoft.Testing.Platform runner.** The SDK
  hosts the test application in server mode, which discards its `--list-tests` output
  (dotnet/sdk#49754), so no name can be read. It now answers `ERROR UnsupportedRunner` naming the
  cause and the way through — `run_tests test="Namespace.Class"` — instead of a confident zero.
- **A run that produced no results is no longer reported as a timeout.** `Unfinished` marks a project
  whenever it wrote no `.trx`, which includes a run that failed in three seconds; `Stopped` then said
  `this run timed out and produced no results`. It now says `produced no results` unless the process
  hit its deadline or the blame collector recorded a hung test — a blame abort exits 1 rather than
  being killed, so the process flag alone is not the oracle.

### Changed

- **Three arguments that host would reject are refused up front rather than forwarded**, because one
  unknown argument costs the whole session there, not just its own option. `run_tests runSettings=`
  is VSTest-only and names `xunit.runner.json` as the way to bound parallelism instead. A `filter=`
  that is not a `FullyQualifiedName` expression is refused naming `test=`, because xunit.v3 accepts
  the VSTest filter syntax only from 4.0.0 — and a compound expression such as
  `FullyQualifiedName~A&Category=Fast` is refused rather than translated to a `--filter-method` that
  would silently match nothing. A workspace where **no** project declares a trx reporter answers
  `ERROR UnsupportedRunner` naming `Microsoft.Testing.Extensions.TrxReport`, instead of guessing
  `--report-trx` at a host that does not have it.
- **The xunit detection accepts the split package layout and single-quoted attributes.**
  `xunit.v3.core` + `xunit.v3.runner.inproc.console` is as much an xunit project as the `xunit.v3`
  metapackage, and `Include='…'` is as valid as `Include="…"`; both used to fall through to the
  platform reporter and refuse the session.
- `MarkupProfileE2ETests`' narrowed-surface budget is raised from 20 705 to 20 740 tokens, for the
  one clause each that `run_tests`' `filter` and `runSettings` descriptions need to say they behave
  differently under that runner. Both clauses were cut twice first; what is left is the contract, and
  a parameter description that does not carry it is how an agent forms a plan the runner will refuse.
- `DocsCoverageE2ETests.SkillTokenBudget` is raised from 22 489 to 22 700 tokens, for the paragraph
  `SKILL.md` needs to teach the Microsoft.Testing.Platform behaviour. A skill that does not mention a
  runner it now drives would send an agent back to `Bash: dotnet test` on every such repository.

## [0.41.1] - 2026-08-19

**`v0.41.0` was tagged and never published.** Its Release workflow stopped at the `Test` step, before
the pack and the push, so no `0.41.0` package exists on nuget.org; `0.41.1` is the first published
build of everything listed under it below. The tag is left where it is - a pushed tag is the identity
of a build and is never moved.

### Fixed

- **`StartInfo_ForEveryOtherVariable_LeavesItInherited` no longer races the installer tests.** It
  asserts that every ambient environment variable reaches the child, reading the environment on both
  sides of the call - so a sibling class that sets or clears `TERSE_HOME` / `CLAUDE_CONFIG_DIR`
  between those reads failed it. Those two names are now excluded by name. The race was always there;
  the ~21 s this release adds to `ChildProcessTests` widened the window enough to hit it on the
  release runner's ubuntu leg.

## [0.41.0] - 2026-08-19

**Response format changed.** A `run_tests`, `list_tests` or `build` whose process tree is killed now
carries the output the run had already printed, followed by `TIMED_OUT after <n> ms` — or
`CANCELLED after <n> ms` when the caller cancelled — where it used to carry that marker alone.

### Fixed

- **A timed-out run no longer discards everything the child wrote.** `ChildProcess` drained stdout
  and stderr with `ReadToEndAsync`, so when the deadline cancelled those reads every byte already
  read was thrown away and the answer was `FAILED with no error-severity diagnostic; last output
  lines:` followed by nothing but `TIMED_OUT after <n> ms`. The streams are now copied into a
  buffer as they arrive, the deadline governs the **process** rather than the pipes, and the kill is
  followed by a bounded drain — so the tail shows how far the run had got. A timed-out run also
  carries `remedy: … raise timeoutSeconds, or narrow the run with test= or filter=`, because the
  measured response to a bare timeout was to retry with a bigger number. This is the case
  **I286**'s blame collector cannot reach: a run that is merely slower than its deadline has no
  hanging test to name. Covered by
  `RunAsync_WhenTheDeadlineExpires_KeepsWhatTheChildAlreadyWrote` and
  `RunTests_WhenTheDeadlineExpiresBeforeAnyResult_KeepsWhatTheRunHadAlreadyPrinted`. Closes **I299**.
- **A partial capture is never presented as a whole one.** The drain that follows the child's exit is
  bounded, so a grandchild holding the inherited stream can leave the captured text short. That fact
  is now carried on the run: `build`, `run_tests` and `list_tests` never condense such a result to
  their one-line green form and add `WARNING the process exited but its output stream stayed open, so
  what was captured is incomplete` — a `list_tests` whose capture was cut short would otherwise answer
  a short list of test names as though it were the whole suite — and a batch keeps the fact rather
  than losing it in the merge. `changed_files` / `diff_symbols` / `diff_text` / `history`, where the
  stream **is** the answer, fail instead of returning a truncated one. Covered by
  `RunAsync_WhenADetachedGrandchildKeepsThePipeOpen_AnswersAndSaysTheCaptureIsIncomplete` and
  `Merge_WhenOneProjectsCaptureWasIncomplete_NeverLetsTheBatchClaimAWholeOne`.
- **A cancelled request is no longer reported as a timeout.** The deadline and the caller's
  `CancellationToken` share one source, so a client cancellation used to answer `TIMED_OUT` — and now
  a `remedy:` telling the agent to raise `timeoutSeconds`, which is the retry this release exists to
  stop. A run stopped by its caller answers `CANCELLED after <n> ms`, carries no remedy, and is kept
  out of the lock recovery exactly as a timed-out one is. Covered by
  `RunAsync_WhenTheCallerCancels_DoesNotReportItAsADeadlineTimeout` and
  `RenderNoResults_ForACancelledRunWhoseTailHoldsALockSignature_DoesNotClaimALockedOutputBlockedIt`.
- **A timed-out run is no longer read as a locked one.** The retained tail can now carry `MSB3021`
  or `being used by another process`, which is the signature that unloads the workspace and runs the
  whole thing a second time — so a run that spent its whole deadline could have spent it twice. The
  lock recovery is now reachable only from a run that actually exited. Covered by
  `RenderNoResults_ForATimedOutRunWhoseTailHoldsALockSignature_DoesNotClaimALockedOutputBlockedIt`.
- **A stopped `list_tests` no longer answers a partial name list as the whole suite.** Retaining the
  output gave `list_tests` names to print, and printing them suppressed the failure block entirely —
  so a listing killed at its deadline came back as a clean, short, wrong answer. A stopped listing now
  carries `WARNING the process tree was killed after <n> ms, so this listing is partial and is not the
  whole suite` and its own remedy. `run_tests` gained the matching half: a batch where one project
  finished and another was killed reaches the partial-results path, which now carries the deadline
  remedy too. Covered by
  `RenderTestNames_ForAStoppedRunThatHadAlreadyPrintedSomeNames_NeverPassesThemOffAsTheWholeSuite`
  and `RenderTest_ForATimedOutBatchThatAlreadyHasResults_StillCarriesTheDeadlineRemedy`.
- **A process whose grandchild keeps the inherited pipe open can no longer outlive its answer.** The
  drain that follows the child's exit is bounded, so a detached grandchild holding stdout ends the
  wait after the grace instead of holding the call to the deadline.

## [0.40.0] - 2026-08-17

**Response format changed.** `format` — and every mode of `cleanup` that reformats — now collapses a
run of two or more blank lines between members down to one, so a file that `add_member` left with
double blanks is rewritten by the tool that owns whitespace. `format verify=true` therefore names
files it used to accept; that is still the wider sweep, not the CI gate, and
`cleanup verify=true fix=style` / `fix=analyzers` are unchanged and stay byte-equivalent to CI.

### Added

- **`run_tests` names the test that was still running when a run was stopped.** Every run now passes
  `--blame-hang-timeout` at 80 % of `timeoutSeconds` with `--blame-hang-dump-type none`, so VSTest's
  blame collector writes its sequence file before the process tree is killed. A run that produces no
  results ends with `WARNING the run was stopped while these test(s) were still running: <names>`
  instead of only `no test results were produced` — the bisection that used to cost six `run_tests`
  calls and about two hours of wall clock is now one call. Covered by `HangSequenceTests` and by
  `RunTests_WhenATestNeverFinishes_NamesThatTestInsteadOfAnsweringNothing` against the new
  `fixtures/HangSolution`. Closes **I286**.
- **`run_tests runSettings=` passes VSTest RunSettings overrides through as one trailing
  `-- Name=Value` block.** That is the layer governing parallelism *inside* one assembly —
  `xUnit.MaxParallelThreads`, `xUnit.StopOnFail`, `MSTest.Parallelize.Workers`,
  `NUnit.NumberOfTestWorkers` — which `parallel` deliberately does not touch. An entry that is not
  `Name=Value` is refused before anything runs, exactly as `properties` is. Covered by
  `RunTests_WithRunSettings_ReachesVSTestAndBoundsTheRunInsideTheAssembly`. Closes **I291**.
- **`history tags=true` lists the repository's tags**, newest version first, one line per tag with the
  short sha it names and its date, bounded by `maxResults`. It is refused beside `baseRef=`, `path=`,
  `contains=`, `message=` or `commit=` rather than ignoring them, and `ToolGuard` now denies a
  `git tag` **listing** (`git tag`, `git tag --list`, `git tag -l "v*"`) while leaving every tag
  mutation — create, annotate, delete, push — on the shell. Covered by
  `History_WithTags_ListsTheRepositoryTagsNewestFirstWithTheCommitEachNames` and
  `Guard_ForAGitTagListing_DeniesItAndNamesHistoryTags`. Closes **I288**.
- **`edit_text row="I286" toPath=…` moves one markdown table row.** The row is matched by its **first
  cell**, cut from the source table and appended to the last table of the target, and `newText=`
  beside it is what lands there — so closing a backlog row costs its identifier plus the rewritten
  row, not the row's full text twice. An identifier matching no row, or more than one, is refused
  saying which; `row=` without `toPath=` is refused rather than silently dropped. Covered by
  `EditText_WithRowAndToPath_MovesThatRowAndRewritesItWithoutSendingItsOldText`. Closes **I289**.

### Changed

- **`replace_symbol` warns when the replacement carries none of the attributes it replaced.** A
  declaration sent without its `[McpServerTool]` silently un-advertised a tool while the build,
  `analyze` and `get_diagnostics` all stayed clean; the edit still applies — dropping an attribute is
  sometimes the intent — but the response now ends `WARNING attributes dropped: McpServerTool,
  Description`. Covered by
  `ReplaceSymbol_WhenTheReplacementCarriesNoneOfTheAttributesItReplaced_NamesThemInsteadOfUnwiringSilently`.
  Closes **I287**.
- **`run_tests projects=` refuses the same project twice.** Two entries resolving to one `.csproj`
  answered a merged verdict in which six tests failed purely from two invocations racing the same
  assembly. The batch is now refused with `ERROR InvalidArgument` naming the duplicate. Covered by
  `RunTests_WithTheSameProjectTwiceInABatch_IsRefusedInsteadOfRacingTheAssemblyAgainstItself`.
  Closes **I292**.
- **A locked-build `holder pid=` line now carries the executable the process is running**, relative to
  the workspace root when it lives inside it — which is what tells a test host running out of this
  tree's own `bin/` from another session's. Covered by
  `LockHolders_ForThisProcess_NamesTheExecutableItRunsSoTheCommandLineNeedsNoShellOut`.
  Closes **I290**.
- **`format` collapses a run of blank lines between members.** The fold is syntax-aware — it edits
  trivia, never token text — so a raw string literal cannot be rewritten by it. Covered by
  `Format_WithARunOfBlankLinesBetweenMembers_CollapsesThemInsteadOfLeavingThemToTheShell`.
  Closes **I293**.
- **Two token budgets were raised to their measured values, and to nothing more.** The three new
  parameters cost the advertised surface **301 tokens** on the narrowed 57-tool profile
  (`MarkupProfileE2ETests`, 20 379 → 20 705) and `SKILL.md` **719 tokens** (`DocsCoverageE2ETests`,
  21 770 → 22 489), after the descriptions and the skill prose were trimmed by 155 and 120 tokens
  respectively. Against this repo's own break-even — one advertised tool is ~255 tokens and pays for
  itself at 32 calls per 508 sessions — three parameters that each remove a measured shell fallback
  clear it. The full-surface budget (25 900) was **not** raised: it absorbed the change.
- **Review round fixes, all found by the fresh-context reviewer before the push.** `history tags=true`
  dereferences an **annotated** tag to the commit it names (`%(*objectname:short)` with a lightweight
  fallback) — it was printing the tag object's sha, which matched nothing `history` lists, on the very
  release flow the row was written for. The blame window is now `timeoutSeconds - 15s` and is passed
  only when that leaves a margin (above 30 s), instead of a flat 80 % measured against a different
  clock than VSTest's per-test timer; `timeoutSeconds` says so. A serial `parallel=1` batch stops when
  a project produces no results, not only when the tool's own deadline elapses — blame can now end a
  hung project *before* that deadline, which would have let the rest of a ten-project batch run on.
  `replace_symbol` compares attribute **sets**, so dropping one of two attributes is named where only
  dropping all of them was before — which is the original `[McpServerTool]` incident minus one
  attribute. The `exe=` path uses `PathBoundary.Contains`, so `C:\repo` no longer swallows
  `C:\repoEvil` and Linux stays case-sensitive.
- **A project that produced no results counts as unfinished, whatever stopped it.** `Unfinished` keyed
  on the tool's own deadline, so once blame could end a hung project *before* that deadline the batch
  under-counted: `1 of 2 project(s)` where two produced nothing. It now also asks whether the
  project's results slot holds a `.trx` **and no blame sequence file** — a blame abort writes a
  *partial* `.trx`, so the presence of results alone reported a hung project as finished and let the
  rest of a serial batch run on. Caught by CI on **macos and ubuntu only** — windows passed because
  the tool's own tree-kill won the race there, which is exactly the platform split this repo warns
  about, and it took two CI rounds because the first fix keyed on the wrong artifact.
  Covered by `Unfinished_UnderAConcurrentBatch_NamesOnlyTheProjectsThatTimedOut` and
  `Unfinished_UnderASerialBatchThatStopped_NamesTheTimedOutProjectAndEveryProjectItNeverStarted`,
  both now driven by real results slots rather than run objects alone.





## [0.39.0] - 2026-08-17

**Response format changed.** A `run_tests projects=` batch no longer stops at the first timeout by
default, so the `WARNING the batch stopped at the first timeout; M of N project(s) produced no results`
line is now emitted only under `parallel=1`. A concurrent batch answers
`WARNING M of N project(s) timed out; the rest of the batch still ran`, and a batch whose shared build
fails or times out answers the build's diagnostics followed by
`WARNING the batch build of <project> timed out, so no project ran`, and a batch where **every**
project timed out says so rather than claiming the rest still ran. `elapsedMs` on a successful
concurrent batch is now its **wall clock** plus the builds that preceded it, rather than the sum of
its test processes.

### Added

- **`run_tests` runs a `projects=` batch concurrently, and takes `parallel` to govern it.** `parallel`
  defaults to `0` = one test process per core — the same scheduling an IDE test runner uses — is
  bounded by the number of projects in the batch, and answers `ERROR InvalidArgument` with a remedy
  outside `0`-`10`, the batch cap. Every project of a batch that runs concurrently is built up front,
  one build per project and scoped to exactly the projects that will run, and each is then executed
  with `--no-build`, because N projects that each rebuild the shared graph at the same time is the
  MSBuild contention this repo already tracks as its own build flake. Scoping the build to the batch
  is what keeps `changed=true` selective and keeps `targetFramework` off projects that never declared
  it. `parallel=1` restores the previous serial run, including its stop-at-the-first-timeout
  behaviour, and is the only mode that leaves later projects unrun. **A run with a single project
  ignores `parallel` entirely and is byte-for-byte unchanged**, which is every `run_tests` call that
  does not pass `projects=` or reach a multi-project `changed=true` selection.
  `TestRunRequestTests` covers the degree and the serial/concurrent mode it resolves to — including a
  host whose core count resolves the degree to 1, where the mode must stay concurrent — and
  `DotnetRunnerTests` covers the timeout wording and which projects a batch names as unfinished in
  each mode.
  `ChangedTestSelectionE2ETests.RunTests_WithAConcurrentBatchOfTwoProjects_MergesBothIntoTheVerdictParallelOneReaches`
  asserts the two modes reach the **same** verdict once the timings are stripped, against
  `fixtures/SelectionSolution`, whose two independent test projects are what makes a genuinely
  concurrent batch observable.

### Changed

- **Each project of a batch writes its `.trx` into its own subdirectory** of the run's results
  directory, and `TERSE_RESULTS_DIRECTORY` points at that per-project subdirectory. `dotnet test` names
  a `.trx` after the user, machine and a second-granularity timestamp, so two concurrent projects could
  otherwise collide on the filename. **A single-project run still gets the results directory itself**,
  so the variable an external suite reads is unchanged there. The parser already globbed recursively,
  so nothing downstream changed;
  `BacklogClosureE2ETests.RunTests_WithParallelOne_StopsTheBatchAtTheFirstTimeoutAndNamesWhatProducedNoResults`
  is the rewritten form of the test that pinned the old serial contract. A batch build that fails
  reports only that build's own `elapsedMs`; the time its predecessors spent is not folded in.
- **`timeoutSeconds` also bounds each project's pre-fan-out build**, and a build that exceeds it names
  the project rather than surfacing as an unattributed failure. The remedy it offers depends on why it
  failed: `noBuild=true` is never suggested after a compile error, because running the previous
  binaries would answer `run_tests PASSED` for code that does not compile —
  `ChangedTestSelectionE2ETests.RunTests_WhenABatchsOwnBuildCannotFinish_NamesTheProjectAndNeverOffersNoBuild`.

## [0.38.0] - 2026-08-16

**Response formats changed.** Every position `analyze`, `get_diagnostics` and `gate` print now carries the
addressable id of the declaration containing it - `OrderService.cs:15:16 OrderService.Unused: …` -
so a record line has one more token before its `: message`. `workspace_status` gains a
`WARNING workspace=diverged` line when a document's in-memory text no longer matches disk, and a
`disk=in-sync` line plus an advertised-cost breakdown under `verbose=true`. A capped `changed_files`
summary counts **files** on both halves rather than rows against files. A failure carrying an
MSBuild build-host RPC exception is answered as the new `ERROR Transient` instead of `ERROR Internal`.
`edit_text`'s `path` is no longer required. Under SemVer these are breaking changes expressed, per
major-version-zero, as a MINOR bump.

### Added

- **`edit_text section="## Open" toPath=other.md` moves a markdown section between files in one
  write.** Splitting the 205 KB backlog cost a 13 KB `read_text section=` plus a 9 KB `write_text`
  that re-sent text the server already held - ~5 500 tokens for a move that changes no content. The
  section is now cut from `path` and landed in `toPath` as one write, answered as one line per changed
  file; `place=prepend` puts it at the top of the target, anything else appends it. `occurrence=`
  picks the source section when the heading repeats, both paths must already exist and be markdown,
  naming the same file twice is refused rather than duplicating the section, and `toPath` cannot be
  combined with `oldText`, `newText` or `edits`. Locked by
  `EditText_WithToPath_MovesTheSectionIntoTheOtherFileInOneWrite` and
  `EditText_WithToPathNamingTheSameFile_IsRefusedRatherThanDuplicatingTheSection`. (I285)

- **`edit_text` no longer needs a top-level `path` when every batched entry declares its own.** A
  cross-file batch where each entry carried its own `path` was refused with `missing path`, so the
  whole payload - ~1 200 tokens on the call that produced this row - had to be re-sent with an
  arbitrary top-level `path` picked from one of the entries. `path` is now optional; a batch with a
  path-less entry is still refused, and the refusal names the entry by index. (I282)

- **`ERROR Transient` - a failure that is worth retrying, and says so.** MSBuild's out-of-process
  build host can drop the RPC that Roslyn's apply path uses when a new `.cs` document is added; that
  surfaced as `ERROR Internal: RemoteInvocationException`, whose remedy says "this is a server defect
  ... report it". Any exception chain carrying a `RemoteInvocationException`, `ConnectionLostException`
  or `RemoteRpcException` now answers `ERROR Transient` with the retry, and says nothing was written.
  The apply itself is now taken under the same process-wide MSBuild evaluation lock `ProjectGlobs` and
  `project_properties` already use, so a `ProjectCollection` evaluation and a build-host evaluation can
  no longer overlap. The remedy says the project file was restored and a file the edit was adding may
  already be on disk, because that is all the call site can prove. Locked by `TransientFailureTests`
  and `ConcurrentNewCSharpWrites_IntoOneProject_AnswerOnlyASuccessOrAnEditConflict`. (I281)

- **Two token budgets are re-baselined, with the growth measured.** `edit_text` gained `toPath` and
  `read_text` gained `occurrence`, so the markup-narrowed `tools/list` grew from 20 250 to **20 379**
  tokens (+129, 0.6 %) after every description this release touched was trimmed back; `SKILL.md` grew
  from 21 100 to **21 770** tokens (+670, 3.2 %) for the nine behaviours it now teaches. Both budgets
  are set to the measured value, so the next change cannot give the trimming back.

- **A census gate over `CHANGELOG.md`'s own version headings and link definitions.**
  `ChangelogReferenceTests` now asserts that every `## [X.Y.Z]` heading has a link definition, that no
  definition names a heading that is not there, that `[Unreleased]` compares against the newest
  version, and that every `git tag --list v*` has a heading - minus `v0.15.1`, a tag created on the
  0.15.0 commit by mistake, which carries a written reason and a ratchet. It found two live defects on
  `main`: a `[0.28.0]` link definition with no heading, and the shipped `v0.28.0` release having no
  section at all. The `## [0.28.0]` section is restored from its own commits and marked as
  reconstructed. Locked by `EveryVersionHeading_HasALinkDefinition_AndEveryDefinitionNamesAHeading`,
  `EveryVersionOlderThanTheNewest_NamesATagThatExists`, `EveryTag_HasAVersionHeading` and
  `TheUnreleasedComparison_PointsAtTheNewestVersion`. (I280)

### Changed

- **`replace_symbol addTo=` refuses a leaf name that names two containing types.** It matched the leaf
  name only and returned the first hit, so two targets whose containers are both called `Duplicate` in
  different namespaces silently landed the new members in whichever came first - undetectable from the
  response. It now compares the qualified name when the reference carries a `.`, and refuses naming
  both candidates when a bare leaf matches more than one, so `addTo=Fixture.Broken.Alpha.Duplicate`
  is the way through. (I279)

- **`read_text ref=` and every other git answer are decoded as UTF-8.** The child process inherited
  the console code page, so an em dash came back as `ΓÇö` on Windows: a historical read could not be
  compared with the working tree, and text copied out of one would have written the corruption into
  the file. `GitRunner` now sets the child's standard-output and standard-error encoding explicitly.
  `dotnet` is deliberately left on the inherited encoding - MSBuild writes in the console code page,
  and forcing UTF-8 there would corrupt what it currently gets right. Locked by
  `ReadText_AtARef_DecodesGitsOutputAsUtf8`, which commits a real UTF-8 file into a temp repository
  and reads it back. (I284)

- **The batch steer no longer fires on a run of ranged reads.** Three consecutive `read_text` calls
  that each needed a **different** line range were told to send the next ones as `paths=[...]`, which
  cannot express a per-entry range - the steer asked for a call that would answer the wrong lines. A
  `read_text` carrying `startLine`, `endLine`, `tail` or `section` now breaks the run instead of
  extending it, so it neither steers nor counts. Whole-file reads still steer from the second call.
  (I283)

- **`changed_files` counts files on both halves of a capped summary.** Once an untracked directory
  folded, the shown half counted **rows** and the total half counted **files**, so the same summary
  carried two different units - `1/15 files truncated` for a shown row covering eight of them. The
  shown half now sums the files each shown row covers, the way `find_files depth=` already does. (I278)

- **The advertised-schema compaction drops `default` at parameter depth only.** It dropped any key
  named `default` at any depth, so a member called `default` inside the item schema of `files=` or
  `edits=` would have vanished from the advertised contract without a census gate noticing - the
  parameter census only reaches top-level properties. The compactor now walks root -> `properties` ->
  parameter and removes the key there; everything below is copied through. The 2 672 characters per
  `tools/list` the compaction is worth are unchanged. (I277)

- **`search_symbols` no longer answers a filtered query off-filter.** The referenced-assembly fallback
  holds named types only and is in neither half of the solution, so `kind=method` fell through to it
  and could answer with a class the caller had excluded, and `scope=src` could answer with a symbol
  that is in no project. Both now answer `0 symbols` plus the reason and the parameter to drop; a type
  kind still reaches the fallback. (I276)

- **The `guard=absent` and `skill=absent` warnings are decided before the transport starts.** They were
  published by a fire-and-forget maintenance task begun one line above `host.RunAsync`, so the first
  `workspace_status` of a process - the orientation call the warning exists for - could answer without
  them. `McpHost` now awaits one asset probe and publishes it before the transport begins; the
  maintenance pass still refreshes and re-publishes afterwards, and a probe that throws is swallowed
  rather than failing startup. (I275)

- **`workspace_status` reports a document whose in-memory text no longer matches disk.** A concurrent
  session reverting a file the workspace still holds is undetectable from inside terse - every read
  answers from the same snapshot that is wrong - and the only way out was two `Bash: grep -c` calls.
  The status now compares the documents changed since load against their bytes and answers
  `WARNING workspace=diverged - N document(s) differ from disk: <paths>` with the reload to run;
  `verbose=true` adds `disk=in-sync probed=N of M` so a clean check is visible too. It probes only the
  files **this server wrote**, taken from the undo history and capped at 50, so a read-only session
  pays nothing at all and `verbose=true` says `disk=not probed` - the orientation call never walks the
  solution. (I274)

- **`workspace_status verbose=true` breaks the advertised token total into what it is spent on.**
  `advertised=88 tools 25154 tokens` now gains a second line -
  `toolDescriptions=N parameterDescriptions=N schemaFrame=N names=N` - so the one number this
  repository optimises against can be attributed without driving the server over stdio from a python
  script, which is how the evidence for `I266` had to be gathered (~15 minutes per measurement). It
  stays behind `verbose=true`: it is a maintainer question, not an agent one. (I273)

- **`section=` takes `occurrence=`, on `edit_text` and on `read_text`.** A heading that deliberately
  repeats - `### Added`, once per release in `CHANGELOG.md` - answered `'### Added' names 36 sections`
  with a remedy ("pass the heading with its level") that the call had already followed, and the only
  way in was an `oldText` anchor. The refusal now names `occurrence=1..N` and the start line of each
  candidate, so the index is picked without a re-read, an index past the last names the range it could
  have picked, and `read_text occurrence=` without a `section=` is refused rather than ignored. (I272)

- **A glob carrying `{` or `}` is refused instead of answering `0 matches`.** Brace expansion is not
  implemented, so `**/*.{md,yml}` matched nothing and read as "the string occurs nowhere" - a
  confidently wrong negative that cost a call, a retry, and twice nearly a wrong conclusion.
  `find_files glob=`, `search_text`/`search_regex` `glob=` and `exclude=`, and `changed_files exclude=`
  now answer `ERROR InvalidArgument` naming the supported syntax. (I270)

- **`analyze` and `get_diagnostics` name the declaration each finding sits in.** Every position is now
  followed by the addressable id of the declaration containing it -
  `src/Fixture.Trading/OrderService.cs:15:16 OrderService.Unused` - so the fix list is symbols you can
  feed straight to `get_symbol_source`, not coordinates you first have to turn into symbols. `gate`
  carries the tag too, through the same `AnalysisService.FindingsAsync`. Measured
  on the 12-site `RS0030` sweep that produced this row: the `get_file_outline paths=[5]` it used to
  cost was ~2 900 tokens, of which nine lines were read. A finding whose location has no source tree is
  left exactly as it was. `build` is deliberately **not** covered: it releases the workspace lease
  before shelling out, so no compilation is available to map its positions onto. (I269)

- **The improvements backlog is two files.** `IMPROVEMENTS.md` now carries `## Open` alone, and every
  closed row moved to `IMPROVEMENTS-ARCHIVE.md` under `## Closed`, with a one-line pointer in each file
  to the other — the split Keep a Changelog 2.0.0 prescribes for a history file that has outgrown one
  document. At `ff4423a` the single file was **205 790 bytes** for **12 open rows and 319 closed ones**,
  so every read of the work that is still open paid ~51 000 tokens; the open backlog is now **10 475
  bytes**, **under 6 %** of that. `BacklogShapeTests` reads both files, and additionally asserts each
  file's pointer line and that the archive is never empty.

## [0.37.0] - 2026-08-15

**Response formats changed.** `analyze` and `get_diagnostics` now fold findings that share an id, a
severity and a message onto **one** line carrying every position, so a record line can carry several
comma-separated positions before its `: message`. `cleanup verify=true` and `format verify=true` append
the step to each named file (`Foo.cs  whitespace`). `changed_files` folds a directory contributing more
than five untracked files into a single `dir/**` row, whose first token is a glob rather than a path -
it is excluded from the `paths=[...]` batch line for exactly that reason. `project_properties` answers
MSBuild's evaluated properties and appends the file that set each. **The advertised tool schemas no
longer carry a `default` key**, and a name that matches no source declaration is answered from the
referenced assemblies instead of `0 symbols`. Under SemVer this is a breaking change expressed, per
major-version-zero, as a MINOR bump.

### Added

- **`find_files depth=N` answers the shape of a tree instead of its files.** Everything below the
  Nth path segment folds into one `src/TerseSharp.Core/**  x94 files` row, the way `changed_files`
  folds an untracked directory; the count line still counts every file, a directory holding a single
  match is still printed as that file, and a folded row is a glob rather than a path, so it is left
  out of the closing `paths=[...]` batch line. Measured on this repository: `find_files
  glob=**/*.cs depth=2` answers 11 rows where the flat listing answers 367. Closes `I263`.
- **A name no source declaration matches is now resolved against the workspace's referenced
  assemblies.** `search_symbols query=JsonSerializer` answered `0 symbols` and
  `get_type_outline symbolId=System.Threading.Lock` answered `NOT_RESOLVED`, so every question about
  a framework or NuGet API fell back to the model's own memory - measured at a 25-38 % deprecated-API
  rate in LLM completion. `search_symbols` now falls back to the referenced assemblies when nothing
  in source matched, `get_type_outline` lists a metadata type's public members instead of claiming
  the symbol does not exist, `get_symbol_source` answers the signature plus a `get_type_outline`
  steer rather than `SymbolNotFound`, and `get_symbol` names the assembly and version
  (`at System.Runtime 10.0.0.0 in System.Threading`) where it used to print `at -`. The metadata half
  matches the type name exactly - no CamelHump, no substring - and no body is decompiled. A qualified
  name is checked against the type's own namespace, so `System.Collections.StringBuilder` is refused
  rather than answered with `System.Text`'s; the outline names the id that replied; the listing
  reports what it truncated; and the fallback is wired to the four read tools only, so a name only
  metadata matches still answers a mutating tool on the name it was given. Closes `I264`.
- **The async and sync-over-async hard gates are now compiled, not asserted.**
  `Microsoft.CodeAnalysis.BannedApiAnalyzers` plus a checked-in `src/BannedSymbols.txt` fail the build
  on `.Result`, `Task.Wait()`, `GetAwaiter().GetResult()`, `Thread.Sleep`, the synchronous
  `File.ReadAll*`/`ReadLines`/`WriteAll*`/`AppendAllText`, `StreamReader.ReadToEnd` and
  `XDocument.Load(path)`, each entry naming the replacement to use instead. The rule was written in `CLAUDE.md` and unenforced: 14
  synchronous `File` sites survived in `src/` and the agent emitted 68 more in one measured week. The
  18 pre-existing sites are now `[SuppressMessage]` attributes carrying a written justification each -
  a checked-in, reviewable set ratcheted by `BannedApiTests`, which also asserts every banned symbol
  names its replacement. It compiles the sync-over-async and synchronous-file halves of the gate, not
  all of it: a `FileStream` without `FileOptions.Asynchronous`, and `SemaphoreSlim.Wait`, are still
  prose, and the census row says so. Closes `I265`.
- **A `retryWith` token now holds `add=`, `addTo=` and `usings=`, and a replay by the wrong edit tool
  names the tool that can apply it.** The token held only the rejected declarations, so 3 of the 4
  retries one measured task issued had to re-send the whole payload anyway, and a `replace_symbol_body`
  given a `replace_symbol` token spent a call learning that tokens are per-tool. The retry is now one
  call carrying nothing but the token; passing `add=`/`usings=` again overrides what is held, and the
  refusal reads `retryWith=r3 was issued by replace_symbol, not by replace_symbol_body`. Closes
  `I267`.
- **A declaration that does not parse now quotes the text around the fault and names which
  `declarations=` entry it came from.** `ERROR InvalidArgument: the declaration did not parse: Syntax
  error, '}' expected` named no position, so two ~2 500-character payloads were re-sent blind to find
  a JSON-escaping fault. The message now ends `at offset 27 of 28: public int Unused() => 7 + ;` -
  the same ~80-character window the `JsonException` path already quotes - and a batched
  `replace_symbol` prefixes every entry's failure with `declarations[1]:`, so the faulty entry never
  has to be guessed. Closes `I268`.

- **`read_text columns="Finding,Tool"` projects a markdown table down to the named columns.** A file
  whose whole content is two long tables has nothing `headings=true` can narrow, so "which rows does
  this table hold" cost a clipped read plus a truncated `search_regex matchesOnly` sweep. It now costs
  one call returning one line per row. A column no table under the read declares is refused naming the
  columns that exist - **even when the other columns matched**, because a projection that silently drops
  a mistyped header answers a question the caller never asked; the refusal names only the columns that
  missed, and each existing column once. It composes with `section=`, which scopes the projection to
  that section's tables instead of being overridden by it - and a refusal under a section says so
  (`names no column of section '## Open' of notes.md`) plus how to widen it, because the columns it
  scanned are that section's, not the file's. `maxLines=` bounds the rows so the summary can report
  `2/4 rows truncated`, and `headings=true`, `startLine=`, `endLine=` and `tail=` beside it are all
  refused rather than one of the two silently winning: a projection is addressed by table, not by
  line. Closes `I255`.
- **`write_text ref=HEAD` restores a file's content from a git ref.** `undo_last_change` holds Roslyn
  solution snapshots, so a corrupted `.csproj` or `.md` write had no in-server way back and the only
  recovery was `Bash: git checkout --`. The restore goes through the same compile gate and the same
  diff response as any other write. Closes the shell-out half of `I239`.
- **`write_text` warns when it writes HTML-escaped markup.** Content carrying `&lt;` or `&gt;` and no
  raw `<`, written to a `.csproj`, `.props`, `.targets`, `.xml`, `.xaml`, `.resx` or `.slnx`, now keeps
  the full response and names `write_text ref=HEAD` as the way back, instead of answering
  `changedLines=5` for a file that is no longer markup. Closes the detection half of `I239`.
- **`list_projects path=<file>` answers which project compiles that file.** The question behind every
  "will my edit be compile-gated" needed reading `ProjectGlobs`, `DocumentLookup` and the `.csproj` by
  hand. It now answers from the same evaluated `EnableDefaultItems`/`EnableDefaultCompileItems` the
  edit path already reads, and says plainly when no project compiles the path. Closes `I241`.
- **`impact_of tests=true` names the test classes that reference a symbol, each as a ready
  `run_tests test=` argument.** They are the direct references only, tagged `HEURISTIC`, so the answer
  narrows a run rather than replacing one; it reuses the reference scan the tool already ran, and only
  a type that actually declares a test is offered, so a `run_tests test=` argument can never match zero
  tests. Closes `I249`.
- **`package_list vulnerable=true` and `outdated=true` answer from the restored graph.** The last
  dependency question with no tool - a known advisory or a newer version - now runs through the shared
  child-process runner, and `ToolGuard` denies `dotnet list package`. The two are mutually exclusive,
  exactly as the CLI's own flags are, and a run that exits non-zero says `FAILED … nothing was examined,
  so this is not a clean bill of health` with the CLI's own output tail rather than a `0 packages`
  summary and a guessed cause. Closes `I253`.
- **`replace_symbol addTo=` names which containing type `add=` lands in.** A batch whose targets do not
  all share one containing type was refused outright even when every appended member belonged to one of
  them; `addTo` must name one of the targets' own containers, so a member can never land in a type no
  target lives in. Closes `I238`.
- **`path` is an alias for `glob` on `search_text`, `search_regex` and `find_files`, and `severity` for
  `minSeverity` on `analyze`.** Those four spellings were 43 of the 98 `InvalidArgument` retries measured
  in a week, on tools whose siblings already accept them. An unknown plural now also names the list
  parameter the tool actually declares. Closes `I258`.

### Changed

- **The advertised schemas no longer carry a `default` key.** Every parameter's default is already
  stated in its own description ("Default false.", "Max results (100)."), so the JSON copy was paid
  for on every `tools/list` and read by nobody: the server binds from the C# default either way.
  Measured on this repository's own 88-tool surface: **107 933 -> 105 261 characters**, 2 672 fewer
  (~668 tokens), and `TokenBudgetE2ETests.TheAdvertisedToolPayload_StaysWithinItsBudget` drops from
  26 600 to 25 900 tokens so it cannot be given back. Closes `I266`, whose proposed ~40 % is refuted
  by the measurement recorded against it in `IMPROVEMENTS.md`.
- **`analyze` folds findings that share an id, a severity and a message onto one line carrying every
  position.** 14 of 19 records for one file were the same `IDE0058` message repeated with a full path
  each; the positions are kept, because they are the fix list, capped at 20 per line with `+N more` so
  a rule that fires thousands of times cannot produce a line no argument can narrow. `get_diagnostics`
  folds the same way, and the summary now names the unit it counts - `N diagnostics, one record per id
  and message` - with a `total=N occurrence(s) folded onto M record(s)` note whenever the two differ,
  so a folded count is never mistaken for a diagnostic count. **`sinceLast=true` still diffs per
  occurrence**: the history records one entry per occurrence, byte-identical entries kept distinct by
  construction, and the fold happens at render time - so adding a second occurrence of an existing
  diagnostic can never report the first as `FIXED`. Closes `I252`.
- **`analyze ids=` reports `NOT_ENABLED <id>` for an id no referenced analyzer declares.** A targeted
  sweep answering `0 diagnostics` was byte-identical whether the rule ran and found nothing or was never
  enabled. Compiler ids, `TERSE001`, and any id the pass actually found - a generator's or the
  analyzer-crash `AD0001` - are never reported, so the note can never contradict the findings beside it.
  Closes `I246`.
- **`cleanup verify=true` and `format verify=true` name the step beside each file** - `whitespace`,
  `fixers` or `fixers+whitespace` - so attributing a `VERIFY_FAILED` costs one call instead of a
  `cleanup dryRun verbose` plus a `format verify=true`. Closes `I240`.
- **A `VERIFY_FAILED` from a mode that also reformats now names the byte-equivalent CI pair.** 40 of 57
  measured `VERIFY_FAILED`s came from `fix=all`, which runs the whitespace formatter the ubuntu leg does
  not, so the verdict said nothing about whether CI would be red. Closes `I257`.
- **`changed_files` folds a directory contributing more than five untracked files into one
  `.research/**  +? -?  ?  x40 untracked` row.** Tracked files stay one per line and the count line still
  counts every file, so nothing is hidden. Closes `I237`.
- **Every mutating tool names the warnings its edit introduced**, up to five and saying `5 of 12 shown`
  when there are more, instead of reporting only `warnings=N (+3)` and leaving an `analyze` that
  re-realizes the compilations as the only way to learn which three. Closes `I247`.
- **`project_properties` answers MSBuild's evaluated properties, each with the file that set it.** It
  read the project file's own XML, so a project whose nine properties come from `Directory.Build.props`
  answered `0 properties` - indistinguishable from a project that declares none. It reports the
  **winning** value of each property, not every intermediate one, so a property overridden in the
  `.csproj` appears once. Properties defined outside the workspace root, which is the SDK's own
  hundreds, are left out, and the evaluation runs off the request thread because MSBuild has no async
  overload. Closes `I244`.
- **`resx_set entries=` refuses a line with no `Key=Value` separator instead of dropping it silently**,
  naming the line numbers as the caller sent them - blank lines are skipped without shifting the count -
  and the repeat steer now names `entries` so the plural is discoverable. A measured 299 calls in four
  runs, the longest 138 consecutive, never used it. Closes `I262`.
- **`workspace_status` and `load_workspace` warn when the `PreToolUse` guard or the skill is not
  installed.** The guard was absent for a whole measured week while the corpus paid 884 `Bash` calls it
  denies, and only 3 of 129 `workspace_status` calls passed `verbose=true`, which was the only place that
  said so. Closes `I256`.
- **`read_text` on a `.cs` file returned verbatim ends with the `symbolIds=[...]` batch line**, when the
  read covered the whole file and it has at most ten members, so the next read is member-scoped. 989 of
  1 608 `.cs` reads passed `verbose=true` and got no steer at all. Closes `I261`.
- **`explore_symbol` and `impact_of` are described by the chains they replace.** Both were called zero
  times in 19 849 measured tool calls while the adjacent navigation pairs they collapse ran 365 times.
  The next scan re-measures the rate; a shipped tool nobody calls is a defect to fix or delete. Closes
  `I259`.

### Fixed

- **`workspace_status` reported the *uncompacted* advertised payload until a second `tools/list`
  arrived.** Its measuring filter was registered innermost, so the first listing was measured before
  `SchemaCompactor` had run; the compactor then mutated the shared `Tool` instances, and every later
  listing agreed by accident. The number now comes from the outermost filter, so it is what the
  client actually receives on the first request and on every one after it. Found by
  `TokenBudgetE2ETests.TheAdvertisedToolPayload_StaysWithinItsBudget`, whose `reported == measured`
  assertion only fires on a server that has served exactly one listing.
- **MSBuild project evaluation is serialized across the process.** `ProjectGlobs` and the new
  `ProjectEvaluation` both load a `ProjectCollection`, and MSBuild's project-root-element cache is not
  safe for concurrent loads of the same project; `project_properties` runs its evaluation off the
  request thread, so the two could overlap. Both now take one shared lock. This is hardening: a
  `RemoteInvocationException` was observed twice in a full E2E run under the unguarded shape and has
  not recurred since, but the link was not proven by a deterministic reproduction.
- **The asset self-check no longer rides on the update check.** `terse` refreshed a stale skill or guard
  only when update checking was enabled (`TERSE_UPDATE=0` turned both off); the asset half now always
  runs, which is what makes the new `guard=absent` warning reachable.
- **A parameter list copied from a signature now resolves when the type carries type arguments or is a
  tuple.** `Weigh(int count)` resolved and `Weigh(Boxed<IHandler> boxed)` did not, because the generic
  branch compared the text after the closing bracket with `SequenceEqual` and never stripped a trailing
  parameter name, and `Normalize` dropped the space after a `)` so a named tuple parameter lost its
  separator. `EveryReferenceAnOutlinePrints_ResolvesBackToASymbol` and
  `GetSymbolSource_ForAnOverloadWhoseParameterCarriesTypeArguments_ResolvesTheShortForm` cover it.
  Closes `I242`.
- **The advertised-payload budget is asserted against the number `workspace_status` reports**, so the
  ceiling can no longer be measured on a narrower surface than the agent pays for. Closes `I250`.


## [0.36.0] - 2026-08-14

### Fixed

- **A parameter list is now matched structurally, so a name an outline printed resolves even when a
  parameter carries type arguments or is a tuple.** Two defects, one symptom: `MatchesType` compared
  Roslyn's fully-qualified display string against the requested text with a single suffix test, so
  qualification could only be omitted at the outermost level — `Unrecognized(RequestContext<CallToolRequestParams>)`
  answered `SymbolNotFound` while `Unrecognized(ModelContextProtocol.Server.RequestContext<ModelContextProtocol.Protocol.CallToolRequestParams>)`
  resolved; and `Split` trimmed `(` and `)` greedily, so a tuple parameter's own parentheses were
  stripped too and `Weigh((Order Left, Order Right))` was counted as two parameters. The comparison
  now matches the head by namespace suffix and then recurses into every type argument and tuple
  element, and the parameter list gives up exactly one enclosing pair of parentheses. The
  fully-qualified spelling still resolves. This also closes the half of the same defect where the
  `nearest:` list of a `SymbolNotFound` printed back a candidate the same call could not resolve,
  because that candidate is `SymbolReference.Brief`'s short form. The fixture gained the overloads
  that make it observable — `Awkward.Weigh(int)`, `Awkward.Weigh(Boxed<IHandler>)` and
  `Awkward.Weigh((IHandler Left, IHandler Right))` — so
  `NavigationToolsE2ETests.EveryReferenceAnOutlinePrints_ResolvesBackToASymbol` can fail; gated by it
  and by `NavigationToolsE2ETests.GetSymbolSource_ForAnOverloadWhoseParameterCarriesTypeArguments_ResolvesTheShortForm`
  plus `SymbolReferenceTests.Parse_ForATupleParameter_KeepsItsOwnParentheses`. A tuple parameter also
  matches the positional spelling — `Weigh((IHandler, IHandler))` finds
  `Weigh((IHandler Left, IHandler Right))` — because `Normalize` now keeps exactly the one space that
  separates a type from an element name and drops every other, and the leaf comparison ignores that
  name. It ignores it **only** on a side that carries no type argument list, so a plain name can
  never be suffix-matched against part of a tuple: `Weigh(IHandler)` and `Weigh(int [])` answer
  `SymbolNotFound` rather than picking an overload that does not exist, asserted by
  `NavigationToolsE2ETests.GetSymbolSource_ForAParameterListNoOverloadDeclares_RefusesInsteadOfPickingOne`.
  An **empty parameter slot keeps its arity**, in every position of the parameter list:
  `Reconcile(Order, )` and `Reconcile(Order,)` still name the two-parameter overload, as
  `Reconcile(, Order)` always did, and an empty slot still matches any type — the rewritten splitter
  emits the trailing slot the old `Trim('(', ')')` loop emitted, so no empty-slot spelling changes
  meaning. One level down it is now **stricter** than before rather than looser: a trailing empty
  argument inside a type-argument list or a tuple no longer vanishes, so `Weigh(Boxed<IHandler,>)`
  and `Weigh((IHandler, IHandler,))` answer `SymbolNotFound` instead of resolving as if the comma
  were not there. Pinned by
  `SymbolReferenceTests.Parse_ForAnEmptyParameterSlot_KeepsItsArity` and
  `NavigationToolsE2ETests.GetSymbolSource_ForAnEmptyParameterSlot_KeepsTheArityItWasAskedFor`.
  Closes **I234**.

- **`write_text` now compile-gates a `.cs` file it is *creating*, not only one it is overwriting.**
  The gate keyed on `DocumentLookup.Find`, which a file that does not exist yet cannot satisfy, so a
  new source or test file was written ungated and answered `changedLines=N` with `errors=0` never
  checked — the ten `CS0103` errors of a file written without its `using` surfaced only at the next
  `gate` call. Both write paths now stage the new file as a document of the project that globs it,
  under the same `EditGate`: the single write and the `files=[...]` batch, where several new files
  still share **one** gate, so nothing at all is written when one of them does not compile. Selection
  is `ProjectGlobs` on the project's *evaluated* `EnableDefaultItems`/`EnableDefaultCompileItems`,
  plus directory containment, minus `bin`/`obj` and the other excluded directories — so **a new `.cs`
  file under no SDK-globbing project stays ungated**, having no compilation to be checked against. It
  is deliberately a directory rule and not an item-by-item one: a project that removes the file with
  `<Compile Remove>` is still gated, which errs toward checking rather than toward a silent pass, and
  `allowErrors=true` is the way past it. That verdict is now memoized on `(path, mtime, length)` in
  `ProjectGlobs.Memoized`, the memo `ProjectFileGuard` already owned, because evaluating a project
  costs ~220 ms and the batch path asks once per file. Gated by
  `CompileGateE2ETests.WriteText_CreatingANewFileWhoseCodeDoesNotCompile_IsRolledBackByTheCompileGate`,
  `…WriteText_CreatingAValidNewFile_AppliesAndLeavesTheProjectFileByteIdentical`,
  `…WriteText_CreatingAFileNoProjectCompiles_StaysUngated` and
  `…WriteText_WithSeveralNewFilesWhereOneDoesNotCompile_WritesNoneOfThem`. The `write_text`
  description says which files are gated. Closes **I235**.

- **`cleanup fix=style` and `fix=analyzers` no longer run the Roslyn whitespace formatter, so
  `verify=true` on either really is the CI command it claims to be.** `FormatService.RunAsync`
  reformatted every document on every mode, which is what `dotnet format style` and
  `dotnet format analyzers` do **not** do — so `cleanup verify=true fix=style` reported
  `src/TerseSharp.Core/ReleaseVersion.cs` on a tree the ubuntu leg accepted, over one character
  (`(< 0, _)` against the formatter's `( < 0, _)`), and the documented byte-equivalence was false. The
  two code-fix modes now apply fixes only; `fix=all` and the default `fix=usings` still remove and
  sort usings and still reformat, so they remain the supersets the docs describe, and `format` is
  still the way to run the whitespace formatter. Measured against a freshly built `terse.dll`:
  `cleanup verify=true fix=style` and `fix=analyzers` on that file go from `VERIFY_FAILED` to clean
  while `format verify=true` still reports it. Gated by
  `CompileGateE2ETests.CleanupVerify_ForStyleAndAnalyzers_IgnoresWhitespaceTheCiCommandsDoNotCheck`,
  observed red with the reformat restored. Closes **I236**.

- **`undo_last_change` no longer reports `reverted the last change` for a write that created a file.**
  A gated new-file write reaches `LoadedWorkspace.TryApplyAsync`, whose history capture skips a
  document the pre-change solution does not hold — so the entry it recorded was empty, and the next
  undo popped it, reverted nothing and said it had. An entry with no captured document is no longer
  recorded at all, so an undo after a creation reaches the previous real edit exactly as before, and
  never claims the creation was undone. Gated by
  `CompileGateE2ETests.WriteText_CreatingAGatedNewFile_DoesNotLetUndoClaimItRevertedTheCreation`.

### Changed

- **`ProjectFileGuard` now attributes MSBuild's expansion of a self-closing `<Project … />` root**, so
  the redundant `<Compile>` item Roslyn writes when a document is added to such a project is restored
  away instead of being left in the user's `.csproj`. Previously the guard refused — the root tag it
  saw in the rewritten file matched no line of the snapshot — and the item survived. Gated by
  `ProjectFileGuardTests.OnlyRedundantCompileItems_WhenMsBuildExpandedASelfClosingRoot_IsAttributable`,
  with `…_WhenAnExpandedRootAlsoGainedAProperty_IsRefused` holding the other direction, and by
  `CompileGateE2ETests.WriteText_CreatingAValidNewFile_AppliesAndLeavesTheProjectFileByteIdentical`.


## [0.35.0] - 2026-08-12

### Added

- **`workspace_status verbose=true` carries the server's own self-checks, so diagnosing terse needs
  no `terse doctor` shell-out.** Four lines join the verbose response, in `doctor`'s own
  `OK`/`FAIL <name>: <detail>` shape and directly above the trailing `terse=<version>`: `roslyn`
  (the selected SDK's Roslyn against the one this build carries — the check that explains a dead
  Razor generator), `assets` (skill and guard install state), `guard coverage` (which measured breach
  class this tree still lets through) and `phases` (`widest=`, `realizeMs`, `outlineMs`, `gateMs`,
  `diffMs` measured on the loaded workspace, which costs a `git diff --stat` spawn and a dry-run
  compile gate - about 0.9 s warm and 3.5 s cold on this repository's own solution). A self-check
  that throws - no `git` on `PATH`, a hand-edited client settings file - reports its own
  `FAIL <name>: the check itself failed` line and never replaces the whole status with an error.
  Diagnosing the server was the one class of question
  this repository's own hard gate forced to the shell: three ~40 s `Bash` shell-outs in the previous
  release-shaped run. The default response is unchanged — no self-check line is emitted without
  `verbose=true`. Gated by
  `BacklogClosureE2ETests.WorkspaceStatus_WithVerbose_CarriesTheDoctorSelfChecksSoDiagnosingTheServerNeedsNoShellOut`.
  Closes **I228**.

- **`edit_text section=` can now write INSIDE a section, not only replace it.** One new parameter,
  `place`: `append` inserts `newText` after the section's last non-blank line, `prepend` directly
  under its heading line, and anything else — an unknown value, or a `place` with no `section` — is
  refused by name rather than quietly falling back to a whole-section replace. It is one parameter
  and not two booleans precisely so "both at once" cannot be expressed. Adding a changelog entry or a
  backlog row had to be anchored on `### Added` instead — 14 such edits in the previous
  release-shaped run, one of which answered `oldText matched 28 times` and needed `occurrence=1`.
  `edits=[…]` entries take `place` too, and a top-level `place` passed *beside* `edits=` is refused
  by the same guard that already refused a top-level `oldText`/`newText`/`section`, rather than being
  dropped without a word. Gated by
  `BacklogClosureE2ETests.EditText_WithSectionAndAPlace_WritesInsideTheSectionInsteadOfReplacingIt`
  `…EditText_WithAPlaceThatIsNotAPlacementOrWithoutASection_IsRefusedRatherThanSilentlyReplacing`
  and `…EditText_WithATopLevelPlaceAndEdits_IsRefusedRatherThanDroppingThePlacement`.
  Closes **I230**.

- **`get_file_outline` parses a `.cs` file that is not a document of the loaded solution instead of
  refusing it.** A path under the workspace root that exists on disk but belongs to no project - the
  `fixtures/**` tree here is deliberately outside `TerseSharp.slnx` - answered `DocumentNotFound` and
  cost one error plus one `read_text` per occurrence, three in the previous run, although
  `OutlineService.FromText` already parsed exactly that shape for `ref=`. It now falls through to
  that parse and appends `HEURISTIC parsed from the file's own text`, so the caller knows the members
  came from syntax rather than from the compilation. Containment is unchanged: a path outside the
  workspace root is still refused. Gated by
  `BacklogClosureE2ETests.GetFileOutline_OnACSharpFileThatIsNotADocument_ParsesItFromTextInsteadOfRefusing`.
  Closes **I231**.

- **`BuildWarningsE2ETests` no longer depends on what ran before it, or beside it.** Four spurious
  failures were observed across three full-suite runs — one `warnings=5` against its asserted 3, and
  three `CS0169` assertions failing behind 133 s builds — while every one of them passed in
  isolation. Two independent causes: the count assertions built the **whole solution**, so the number
  depended on whether the test project happened to be up to date, and the class was the only
  build-heavy E2E class **outside** `TerseServerCollection`, so its `dotnet build` ran concurrently
  with every other class's. The counting builds are now scoped to `project=Fixture.Warning`, whose
  three deliberate warnings all live in one touched file — and because that scoping stops building
  the fixture's test project, the one test that needs both halves loaded now builds the whole
  solution and reloads before it searches. The class also joins `TerseServerCollection`, so its
  builds no longer overlap the thirty-five classes already in it. Extending that membership to the
  other five build-heavy E2E classes was **tried and reverted**: run 31634146607 went red on ubuntu
  and windows, `ChangedTestSelectionE2ETests` falling back to the whole solution (`total=2` against
  its asserted `total=1`), and all five are green outside the collection. That is recorded as a
  reasoned, ratcheted exclusion set in `E2ECollectionCensusTests`, which discovers every E2E class
  that calls `build`, `run_tests`, `rerun_failed`, `list_tests` or `clean` from source and fails on
  one that is neither in the collection nor excluded with a written reason. Gated by
  `BuildWarningsE2ETests.Build_AfterAFailedBuildOfTheWholeSolution_StillReportsOnlyTheWarningsOfTheProjectItWasScopedTo`,
  which runs the failing whole-solution build first and asserts the scoped one still answers
  `warnings=3`. Closes **I232**.

- **`ChildProcessTests.StartInfo_ForEveryOtherVariable_LeavesItInherited` no longer races any test
  that sets an environment variable.** It counted the process's environment, built a
  `ProcessStartInfo`, and asserted the two counts equal — so a variable set or cleared by a
  concurrently running test between the two reads failed it. Observed once on the ubuntu leg of run
  31636905773 as `Expected: 126 / Actual: 127`, a pre-existing race that this release's scheduling
  change happened to expose. It now asserts the property under test — every non-locator variable
  that is still set reaches the child — instead of a count, which is immune to a concurrent addition
  or removal in either direction.

- **The first compile-gated edit of a server process names what the gate did not check.** One line,
  once, never repeated: `gate=semantic - errors=0 means the semantic model is clean; emit-time and
  source-generator errors are NOT checked, so run build once before you push, not after every edit`.
  The previous release-shaped run made **31 `build` calls at ~5.6 s each**, about three minutes,
  almost all of them confirming what a `errors=0 (+0)` edit had already proved — the gap a build
  really closes is the emit path, and nothing said so. The notice is a caveat about the gate's own
  coverage, so it prints in the condensed success response as well; a rejected edit does not spend
  it, and neither does a `dryRun` - which matters because `workspace_status verbose=true` runs a
  dry-run gate of its own and would otherwise have eaten the one notice the next real edit owes.
  Gated by
  `BacklogClosureE2ETests.TheFirstCompileGatedEdit_NamesWhatTheGateDidNotCheckAndNeverRepeatsIt`,
  `…AVerboseWorkspaceStatus_DoesNotConsumeTheGateNoticeTheNextEditOwes` and `GateCoverageTests`.
  Closes **I233**.

- **Three token budgets moved, and the numbers are recorded so the ratchet still bites.** The
  advertised `tools/list` payload goes 24 200 -> 24 400 (measured 24 330 over 88 tools), the
  markup-narrowed surface 19 000 -> 19 150 (measured 19 091 over 57), and `SKILL.md` 19 200 -> 19 600
  (measured 19 570). The growth is `edit_text`'s `place` parameter plus the skill rows that teach the
  five changes above; by I224's measured break-even — ~255 tokens of `tools/list` costs 1.51 M
  base-input-equivalent tokens across 508 sessions against 46 817 BIE per removed API turn — 130
  tokens breaks even at about 17 calls per 508 sessions, and the previous run alone made 14 anchored
  `### Added` edits and 3 `terse doctor` shell-outs. Each budget is set just above its measurement,
  not padded.

### Fixed

- **The one-shot `terse call` probe refuses exactly what the MCP client would.** It bound `--json`
  by parameter name and silently dropped every key no parameter matched, so
  `call analyze --json '{"severity":"info"}'` answered a successful analysis while the server itself
  refused the same call with `ERROR InvalidArgument: unrecognized severity`. The probe is the arbiter
  this repository's own hard gate names for a claim about tool behaviour, so a probe more permissive
  than the server is a confident wrong answer. Both paths now share one
  `ToolArgumentFilter.Unrecognized`, which names the unknown arguments and lists what the tool
  declares. Gated by
  `InstallCommandE2ETests.Call_WithAnArgumentTheToolDoesNotDeclare_RefusesItExactlyAsTheServerWould`.
  Closes **I229**.


## [0.34.0] - 2026-08-12

### Changed

- **The rule that vetoed new tools is replaced by the two numbers that actually decide it.**
  `CLAUDE.md` said *"a 57th tool must beat the one it splits"*; measurement says one extra tool is
  ~255 tokens of `tools/list`, which cached cost **1.51 M base-input-equivalent tokens across 508
  sessions** against **46 817 BIE per removed API turn** — a **break-even of 32 calls per 508
  sessions**, far below the bar that sentence asserted. The real veto is **discoverability**, and it
  is measurable: `explore_symbol` was called 7 times and `impact_of` once in 683 sessions while the
  chains they exist to collapse ran 1 922 adjacent navigation pairs. The rule now says to estimate the
  call count, ship above 32 calls per 500 sessions, and **re-measure the per-tool selection rate on
  the next scan — a shipped tool nobody calls is a defect to fix or delete, not a number to defend.**
  Pricing the surface by the "accuracy degrades past 30-50 tools" figure stays refused: it exists in a
  primary source but carries no eval, dataset, curve or sample size, and two independent measurements
  bracket it badly. Closes **I224**.

- **`diff_text` returns 1 000 lines by default, up from 400, and a truncated answer names the exact
  `maxLines=` that returns the rest.** It truncated on **105 of 133 calls (78.9 %)** — the highest
  steer rate of any tool measured, against `find_files` 23.0 %, `search_symbols` 15.0 % and
  `read_text` 11.1 % — so the caller paid a second call at p50 3 595 ms. The steer now reads
  `narrow with path=, paths= or maxLines=1234`, which is one retry rather than a widening ladder. The
  other three caps are untouched: a wider default there pays the payload on every call that did not
  need it. Locked by `GitToolsE2ETests.DiffText_WhenItTruncates_NamesTheExactMaxLinesThatReturnsTheRest`
  beside the unchanged `…DiffText_NeverReturnsMoreLinesThanMaxLines`. Closes **I220**.

- **The repeat steer fires on the second consecutive call, not the third, and is now an imperative
  naming a count.** `2 read_text calls in a row - pass paths=[...] with the next 2+ in ONE call`.
  Two measurements drove both halves. Reach: over 4 982 plural-capable calls, 1 735 (34.8 %) collapse
  into a ten-item batch, but a steer that first appears on the *third* call reaches only 432 (24.9 %)
  of them — 571 runs are exactly two calls long and end before any third-call steer can be read —
  against 802 (46.2 %) at a threshold of two, worth **+370 calls = 17.3 M base-input-equivalent
  tokens and 1.0 h of model think** in that corpus. Form: W&D (arXiv:2602.07359) measured that a
  model cannot self-select parallel width, while the imperative *"you MUST make at least m but not
  more than m+1 function calls"* moved BrowseComp 66 % → 74 % and nearly halved turns; the shipped
  steer stated a fact and named neither an obligation nor a number. Threshold one stays refused: it
  would fire on the first call of every plural-capable tool. Locked by
  `RepeatSteerTests.Steer_SaysNothingUntilTheSecondCallOfTheSameTool` and
  `BacklogClosureE2ETests.ASecondConsecutiveCallOfTheSameTool_CarriesTheImperativeSteerThatNamesItsPluralParameter`.
  Closes **I218** and **I226**.

### Added

- **An answer-quality gate that scores answers, not bytes.** `AnswerQualityE2ETests` carries 17
  questions a human would actually ask of a codebase — *which members does OrderService declare and on
  which lines*, *who implements IOrderRepository*, *where is it registered for DI*, *what does line 11
  say*, *what did the last commit touching this file do* — each with the facts its answer must carry,
  verified against the fixture. A format or default change that saves tokens by dropping information
  now fails a gate instead of passing a budget. This is the failure mode the prime directive itself
  creates: every token measurement in this space, including this repository's own
  `TokenBudgetE2ETests`, measures **payload size**, which is silent by construction on whether the
  answer was right — and the one published study that measured both found the trade negative, a
  graph-backed MCP agent scoring **83 % answer quality against 92 % for a plain grep-and-read agent**
  at ten times fewer tokens (arXiv:2603.27277). The set is asserted to be at least 14 questions so it
  cannot go vacuous, and a second test reports what answering all of it costs (≤ 4 000 tokens), so
  quality and cost are read together. Closes **I227**.

- **A census gate on semantic redundancy of the advertised surface.**
  `ToolCensusE2ETests.NoTwoAdvertisedTools_DescribeThemselvesNearlyIdentically` computes the word
  overlap of every pair of advertised `[Description]`s — 3 828 pairs at 88 tools — and fails above
  0.45, because merging semantically redundant tools is worth **+8.4 % to +38.6 % tool-selection
  accuracy** across three models and three benchmarks (ToolScope, arXiv:2510.20036), the largest
  published accuracy lever found anywhere in this scan, while adding merely *similar* tools costs
  8-19 % (arXiv:2504.00914). Seven pairs are excluded by design, each with a written reason and
  ratcheted by `…EverySimilarByDesignPair_StillNamesTwoAdvertisedTools`: they are opposite verbs on
  one addressing scheme (`*_add_*`/`*_remove_*`) or a literal/pattern pair, which is not the
  same-thing-twice hazard ToolScope measured. Deleting the low-traffic near-synonyms outright stays
  refused — a client can only call what its list carries. Closes **I225**.

- **`find_files name=`** matches a plain file-name substring, case-insensitively, with no glob syntax
  to get right; it combines with `glob=`, which selects first, and a glob that matched nothing now ends
  with `pass name=<text> to match a file name substring instead of a glob`. Measured: the agent
  preferred a competing server's fuzzy file finder roughly **2:1** — 363 calls against `find_files`'
  191 — and `find_files` carried the **worst error rate of any terse tool measured, 7.3 % (14/191)`,
  with 44 truncation steers. Loosening `glob=` itself stays refused: a glob that silently matches more
  than it says is the confident wrong answer this server exists to prevent, and a separate parameter
  records which semantics were asked for. Locked by
  `FileToolsE2ETests.FindFiles_WithNameAlone_MatchesAFileNameSubstringWithNoGlobToGetRight`,
  `…FindFiles_WithNameBesideAGlob_FiltersWhatTheGlobSelected`,
  `…FindFiles_WithAGlobThatMatchedNothing_NamesTheNameParameterInstead` and
  `…FindFiles_WithNeitherGlobNorName_IsRefusedNamingBoth`. Closes **I223**.

- **`history` — the 88th tool, and the last legal-`Bash` class of any size.** Commits touching a path
  or pathspec, one line each — short sha, author date, author, subject — workspace-relative and
  bounded. `baseRef=` takes a commit, a branch or a range such as `v0.32.0..HEAD`; `contains=` is
  git's pickaxe, which lists only the commits whose diff added or removed that literal and which no
  search over the working tree can answer; `message=` greps subject and body; `commit=<sha>` answers
  one commit's subject and per-file stat instead, and is **refused** beside `baseRef=`, `contains=`
  or `message=` rather than silently ignoring them. Measured: `git log` ran **725 times** — 633 of them
  `--oneline`, 48 with `-S` or `--grep` — and `git show --stat` **103 times** across 683 sessions,
  ~1.9 calls per session and 258 K tokens, against a **32-call** break-even for one extra tool's
  `tools/list` cost. `git blame` is deliberately **not** modelled: it ran once in those 683 sessions.
  The guard now denies `git log` and `git show --stat` in a .NET tree and routes them to `history`,
  routes `git show <ref>:<path>` to `read_text ref=`, and still allows `git blame`, `git difftool`,
  `git stash show`, every index or history mutation, and every `git log`/`git show` **shape `history`
  cannot produce**: `--format=`, `--pretty=`, `-s`, `--name-only`, and on `git log` also `-p`,
  `--stat`, `--numstat`, `--follow`, `--graph`, `--author=` and `-L`. A guard that denies a command
  the server cannot replace is worse than no guard, so `$(git log -1 --format=%H)` and
  `git log -p -- <path>` stay allowed while the plain listing forms do not. `README`, `NUGET_README`, `SKILL.md` and
  `CLAUDE.md` move from 87 tools to 88, the advertised-payload budget from 23 450 to 24 200 tokens on
  that evidence, and the markup-narrowed surface budget from 18 200 to 19 000. Locked by `ToolGuardTests.Inspect_ForGitHistoryInADotNetTree_NamesTheToolThatReplacesIt`,
  the widened `…Inspect_ForAGitCommandTerseSharpReplaces_Denies`, the control
  `…Inspect_ForAGitCommandNoToolReplaces_Allows`, and the whole census set through
  `ToolHappyPathE2ETests` and `ToolCoverageE2ETests`. Closes **I222**.

- **`ref=` on `read_text` and `get_file_outline` reads a file as it was at a git ref.** Historical text
  gets the same treatment as the working tree — the numbering gutter, `startLine`/`endLine`, `tail=`,
  `headings=true`, `section=` and the `maxChars` budget — and a whole `.cs` file answers its **outline**,
  parsed from that revision's own text through a throwaway compilation. `git show <ref>:<path>` ran
  **363 times** across 683 sessions of two 12-week corpora, returning **133 873 tokens** of raw
  uncompressed file text at 2 099 characters a call, and it is the one shell fallback this
  repository's own review gate *mandates*, as the introduced-vs-pre-existing evidence. `ref=` takes one
  `path=`: combined with `paths=` it is refused by name rather than reading only the first, and a ref
  that does not exist answers `ERROR InvalidArgument` rather than falling back to the working tree. A
  ref'd outline deliberately does **not** end with `symbolIds=[…]`, because those ids address the
  loaded solution and not that revision. Locked by
  `GitToolsE2ETests.ReadText_AtARef_AnswersTheOutlineOfThatRevisionAndNotItsWholeText`,
  `…ReadText_AtARef_TakesTheLineRangeAndTailTheWorkingTreeReadTakes`,
  `…GetFileOutline_AtARef_OutlinesThatRevision`,
  `…ReadText_AtARef_IsRefusedWithPathsRatherThanReadingOnlyTheFirst` and
  `…ReadText_AtARefThatDoesNotExist_SaysSoInsteadOfAnsweringTheWorkingTree`. Closes **I221**.

- **Every hit list ends with the argument its consumer takes.** `search_text`, `search_regex`,
  `find_files`, `changed_files` and `find_usages` close with `paths=["src/A.cs", "src/B.cs"]` —
  deduped, at most ten, separators normalized to `/` so the line is valid JSON on every platform, and
  suppressed entirely on a `root=` answer, whose paths are relative to a tree the consumer would not
  resolve against — and `get_file_outline` / `get_type_outline` close
  with `symbolIds=[…]` when they listed at most ten members. Measured over 12 weeks: `read_text` took
  1 710 calls of which 679 (39.7 %) were fusable, yet `paths=` was passed on 5 of 190 calls after it
  shipped, against 63 % for `search_text queries=`; the differentiator is that
  `get_symbol_source` batches at 55 % when `get_file_outline` precedes it — the one predecessor whose
  records already read as arguments — against 0 % for `read_text` after `search_text`, whose records
  the caller must extract and dedupe first. Neither line appears when there is nothing to batch
  (fewer than two distinct entries), and a **wide** outline offers `contains=` instead, because ten
  of a hundred members is a batch nobody asked for. Locked by
  `BacklogClosureE2ETests.SearchText_OverSeveralFiles_EndsWithAPasteReadyPathsArgument`,
  `…FindUsages_AcrossFiles_EndsWithAPasteReadyPathsArgument`,
  `…ChangedFiles_AndFindFiles_EndWithAPasteReadyPathsArgument`,
  `…GetFileOutline_OfANarrowFile_EndsWithAPasteReadySymbolIdsArgument` — which feeds the emitted ids
  straight back into `get_symbol_source symbolIds=` and asserts none answers `NOT_RESOLVED` — and
  `…GetFileOutline_OfAWideFile_OffersContainsRatherThanAnArbitraryTenOfItsMembers`. Closes the second
  **I217**.

- **`doctor` reports per-tree guard coverage**, on a `guard coverage:` line that runs the four
  measured breach classes through `ToolGuard` with this workspace's directory as the hook's `cwd`:
  `read-cs=denied bash-text=denied dotnet-build=denied dotnet-test=denied git-status=denied
  git-diff=denied`. The `assets guard=` line says the hook is *installed*; this one says what it
  actually denies **here**, which is the part that varies — the git rows are cwd-scoped, so a tree
  with no solution or project above it is not covered and now says so instead of being inferred.
  A 12-week scan of 509 transcripts measured 4 932 of 28 978 tool calls (17.0 %) still going to a
  built-in or shell command terse replaces, in trees whose own instructions carried the ban. Locked
  by `ToolGuardTests.Coverage_InADotNetTree_ReportsEveryMeasuredBreachClassDenied`,
  `…Coverage_OutsideADotNetTree_ReportsTheGitRowsAsAllowedBecauseNothingReplacesThem` and
  `InstallCommandE2ETests.Doctor_ReportsWhetherTheGuardCoversThisTreesMeasuredBreachClasses`.
  Closes the second **I216**.

- **`build verbose=true` names what it wrote, and the probe command for it.** One `wrote <path>` note
  per assembly MSBuild reported, and — for `terse.dll` — the exact
  `probe: dotnet "<path>" call <tool> --workspace "<solution>" --json '{…}'` line, because verifying a
  behaviour change against the *freshly built* binary is what this repository's own hard gate
  mandates and the path differed from the one `doctor` prints for the installed tool. A successful
  build without `verbose=true` is still one line. Locked by
  `DotnetRunnerTests.OutputNotes_ForTheServersOwnAssembly_NamesTheProbeCommandForTheBinaryJustBuilt`
  and `…OutputNotes_ForABuildThatWroteNothingElse_NamesNoProbeForAnotherAssembly`. Closes **I215**.

- **A census gate resolves the test names the changelog claims.** `ChangelogReferenceTests` extracts
  every back-ticked test-name-shaped identifier from the two newest `## [` sections — the ones the
  release notes are assembled from — and resolves each against the method declarations of both test
  projects, read from source. A rename that leaves a dead reference behind now fails the build
  instead of being caught by a reviewer, which is how
  `…AddMember_DryRunForAMissingUsing_NamesTheUsingsParameterItWouldNeed` shipped. The discriminator is
  itself covered, so `TERSE_RESULTS_DIRECTORY` and `get_file_outline` are not mistaken for tests, and
  the referenced set is asserted non-empty so the census cannot go vacuous. The exclusion set is
  empty and ratcheted by `EveryExclusionStillNamesSomethingTheChangelogReferences`. Closes **I216**.

- **`doctor` compares the Roslyn this build carries against the one the selected SDK carries**, on a
  new `roslyn:` line, and `FAIL`s when the SDK is ahead. That skew is what silently disabled the
  Razor source generator and every IDE code fix `cleanup fix=style` applies when SDK 10.0.400 reached
  the runners: both are served by the *carried* Roslyn, not the SDK's. Pinning `global.json` fixes
  CI, not users, and until now a user on a 10.0.4xx SDK had only `generator=unavailable` to go on.
  Locked by `InstallCommandE2ETests.Doctor_ComparesTheRoslynThisBuildCarriesAgainstTheOneTheSdkCarries`.

- **`cleanup fix=style` and `fix=all` report `UNAVAILABLE` instead of a confidently clean `no
  change`** when the project registers no IDE code fixer at all. Answering `0 files changed` for a
  fix set that never ran is the confident wrong answer this server exists to refuse; the note names
  the project and points at `doctor`'s `roslyn` line. Locked by
  `CodeFixServiceTests.StyleUnavailable_WhenNoIdeFixerIsRegistered_SaysNothingWasChecked` and
  `…StyleUnavailable_WhenTheFixersAreThereOrTheModeDoesNotUseThem_SaysNothing`. Both close **I217**.

- The shipped `SKILL.md` token budget rises from 18 450 to 19 200 for the behaviours this release
  adds to it. The budget is a ratchet: it moves only in the commit that needs it, with the reason.

- **`workspace_status` reports what the tool surface costs.** A new line reads
  `advertised=88 tools 24192 tokens`, measured on the `tools/list` payload this client actually
  received — after the schema compaction, the profile filter and the markup filter — so it is the
  same number `TokenBudgetE2ETests.TheAdvertisedToolPayload_StaysWithinItsBudget` asserts. Until this
  release the only reader of that number was that test, and three description edits in one session
  each cost a full E2E run to discover they had blown the budget. Locked by
  `TokenBudgetE2ETests.WorkspaceStatus_ReportsTheAdvertisedPayloadTheClientActuallyReceived`, which
  recomputes it client-side rather than matching a literal. Closes **I214**.

- **A rollback caused by a signature change names the declarations that call the member.** When every
  new error of a rolled-back edit is a call-shape error — `CS7036`, `CS1501`, `CS1503`, `CS1729` —
  `EditGate` resolves each error location to the `MemberDeclarationSyntax` containing it and the
  remedy reads `send these callers in the same replace_symbol symbolIds/declarations batch:
  OrderRouter.Retry(Order), OrderRouter.Route(Order), OrderService.SubmitTwice(Order)`. A `dryRun`
  that *would* be rolled back prints the same line under its `WARNING`. The callers are addressable
  ids, so they are fed straight back into `replace_symbol symbolIds=`, which is the edit the tool
  wanted in the first place. Nothing is named when a single error is not a call shape, when a caller
  cannot be resolved, or when more than five distinct declarations call it — an unproven answer costs
  more than none. Locked by
  `EditToolsE2ETests.ReplaceSymbol_RolledBackByASignatureChange_NamesTheDeclarationsThatCallIt`,
  `…ReplaceSymbol_DryRunOfASignatureChange_NamesTheCallersItWouldBreak` and the negative
  `…AddMember_RolledBackForARegressionWithNoImport_NamesNoImportItCannotProve`. Closes **I211**.

- **A complete outline names `contains=` once it is wide enough to need it.** `get_file_outline` and
  `get_type_outline` end with `104 members - narrow with contains=` when nothing was filtered and the
  file or type declares 25 members or more. The `- narrow with` steer used to fire only on a
  *truncation*, and an outline does not truncate: a 49-member type answered ~1 100 tokens with no
  mention of the parameter that would have returned the six members that were wanted. The note is
  silent below the threshold and silent when `contains=` was already passed. Locked by
  `NavigationToolsE2ETests.GetFileOutline_OfAWideFile_NamesTheContainsParameterItNeverTruncatedInto`,
  `…GetFileOutline_OfANarrowFile_NamesNoParameterItDoesNotNeed` and
  `…GetFileOutline_FilteredOnAWideFile_DoesNotSteerToTheParameterItAlreadyUsed`. Closes **I212**.

### Fixed

- **`doctor phases:` was charging a once-per-load compilation to the outline, which is the whole of
  the "per-call latency floor".** `PhaseProbe` timed the *first* semantic call after a cold load, so
  the realization the workspace pays once was billed to `outlineMs`. Measured on this repository's own
  solution before and after separating them: `outlineMs` **2 948.41 ms → 54.50 ms**, with the removed
  cost reappearing where it belongs as `realizeMs=2 748.47`; `resolveMs=0.07 syncMs=0.15` were never
  the problem. `doctor` now prints `realizeMs= outlineMs= gateMs= diffMs=` and its verdict checks the
  two per-call phases instead of a one-off. The corpus reading behind **I219** — `read_text` p50
  3 049 ms on a large solution against `Read` 27 ms — is therefore the realization being re-paid after
  every load and every idle drop, not a per-call floor in the tool; `workspace_status` already reports
  `idle=<n>m compilations=dropped`, and `--idle-minutes` / `TERSE_IDLE_MINUTES` control how often it
  happens. Locked by
  `InstallCommandE2ETests.Doctor_SeparatesTheOncePerLoadCompilationFromThePerCallPhases`. Closes
  **I219**.

- **A qualified name whose type declares no such member no longer blames the name's popularity.**
  `ProbeNames.Probe` answered `ERROR AmbiguousSymbol: name 'ProbeNames.Probe' matches more than 100
  symbols` with the remedy *qualify the name with its containing type* — which is exactly what had
  just been done. `SymbolLookup.ByContainerAsync` had already resolved `ProbeNames` to one type; it
  now answers `ERROR SymbolNotFound: 'ProbeNames.Probe' did not resolve: type 'ProbeNames' declares
  no such member`, with up to five of that type's own members as the remedy, preferring the ones
  whose name contains what was asked for. Two or more types of that name still fall through, because
  the type is then unproven. Locked by
  `NavigationToolsE2ETests.GetSymbolSource_QualifiedByATypeThatDeclaresNoSuchMember_BlamesTheQualifierNotTheName`,
  beside the unchanged bare-name saturation control. Closes **I213**.

- **`global.json` pins the SDK feature band.** `rollForward` was `latestFeature`, which let a
  **10.0.4xx** SDK satisfy a `10.0.300` pin. SDK 10.0.400 reached the GitHub runners on 2026-08-12 and
  broke CI on all three legs — the Razor source generator stopped running (`generator=unavailable`,
  every `RZR###` finding collapsing to `RZR000`) and every IDE code fix `cleanup fix=style` applies
  became a no-op, because both are served by the Roslyn this server *ships*, not the one the SDK
  carries. Falsified against the change set by re-running the previous, green commit's CI unchanged:
  it failed identically. `latestPatch` keeps the 10.0.3xx band the referenced
  `Microsoft.CodeAnalysis` packages match. Logged as **I217**: the underlying lag hits any *user* on a
  10.0.4xx SDK, and pinning CI does not fix that.

## [0.33.0] - 2026-08-12

### Added

- `run_tests` now sets `TERSE_RESULTS_DIRECTORY` on the `dotnet test` process, and `verbose=true`
  returns whatever the run wrote to `$TERSE_RESULTS_DIRECTORY/terse-notes*.txt` under a `run notes:`
  heading, bounded to 20 lines. This is the only channel that survives a **green** run: measured this
  release, a marker written from the test host's own `ProcessExit` — exactly the way `E2ETelemetry`
  wrote its attribution line — never reaches `run_tests`' captured output at any verbosity, because
  the runner captures test-host console output per test. `E2ETelemetry` now writes through the
  channel, so the four numbers it produces (`starts`, `startMs`, `calls`, `callMs`) are readable
  through the tool that runs the suite instead of costing a `dotnet test` shell-out, which is a
  breach. It stays behind `verbose=true`, because the one-line green verdict is a hard gate. Locked by
  `TestToolsE2ETests.RunTests_GreenAndVerbose_ShowsWhatTheTestHostPrinted` and the control
  `…RunTests_GreenWithoutVerbose_HidesWhatTheTestHostPrinted`. Closes **I210**.

- `replace_symbol add=["private static bool Same(…) => …"]` appends **new** members to the type that
  contains the replaced member, inside the same compile-gated edit. A body that calls a helper written
  in the same breath was the single most frequent rollback in this repository's own session log — 35
  `CompileRegression` rejections in one release, 8 in one run — and every one of them cost the same
  three calls: rejected edit, `add_member` for the callee, `retryWith`. It is now **one**. Every target
  of the call must share one containing type (a batch spanning two is refused naming both, rather than
  guessing), a call that replaces that containing type itself is refused, a container that cannot hold
  members — an enum, nested or not — is refused by name instead of being walked past to the enclosing
  class, and — like `usings=` — `add=`
  is not held by a `retryWith` token, so pass it again on the retry. Locked by
  `EditToolsE2ETests.ReplaceSymbol_WithAdd_LandsTheNewHelperInTheSameCompileGatedEdit`,
  `…ReplaceSymbol_WithAdd_WritesBothMembersInOneEdit`,
  `…ReplaceSymbol_WithAddAcrossTwoTypes_IsRefusedRatherThanGuessingTheContainer`,
  `…ReplaceSymbol_WithAddOnTheTypeItself_IsRefused`,
  `…ReplaceSymbol_WithAddOnAnEnumMember_IsRefusedNamingTheEnum`,
  `…ReplaceSymbol_WithAddInsideANestedEnum_IsRefusedInsteadOfAppendingToTheOuterClass` and the control
  `…ReplaceSymbol_WithoutAdd_IsStillRolledBackForTheHelperThatDoesNotExistYet`. Closes **I209**.

- `read_text bytes=true` ends the answer with the file's byte length as `bytes=N` — on every shape the
  tool returns (text, heading map, `section=`, and the outline a whole `.cs` read answers with) and
  once per entry of a `paths=` batch — an **empty** file answers `bytes=0` rather than omitting the
  line, because a parameter that is silently ignored is the confidently-wrong answer this server
  refuses. "How big is this file?" was the last question in this repo's own
  sessions that fell out to the shell: measuring `SKILL.md` across a rewrite cost **4** `Bash` calls
  (`wc -c` ×3 plus `git show HEAD:<path> | wc -c`). It is opt-in because a byte count is noise on the
  reads that want lines. `find_files stamps=true` already answered the same number without reading the
  file, and takes a **concrete path** as readily as a glob — now stated in `SKILL.md` and locked by a
  test, because that is the cheaper of the two calls. Closes **I208**.

### Changed

- **Response format.** A `CompileRegression` whose only new errors are a missing import now names the
  one-call recovery instead of the three-call one. The remedy read
  `add: using System.Collections.Immutable; then replay the rejected text with retryWith`, which is a
  rejected edit plus an `edit_text force=true` on the file header plus a `retryWith`; it now reads
  `retry with usings=["System.Collections.Immutable"] and the retryWith token below, which lands the
  import in the same compile-gated edit`, and the `dryRun` note that used to read `add: using X;` now
  reads `retry with usings=["X"]` — it named a parameter `replace_symbol` also declares, with an
  entirely different meaning, which is the interface-design defect this project refuses to answer with
  prose. The `usings=` parameter it names has existed on
  `replace_symbol_body`, `replace_symbol` and `add_member` since 0.28.0 and was never mentioned by the
  error that most needs it — measured at 2 calls saved per occurrence, on the commonest rollback class
  after callee-after-caller. A `dryRun` that *would* be rolled back names the same parameter without
  a token, because nothing was rejected there and there is nothing to replay. Locked by
  `EditToolsE2ETests.AddMember_RolledBackForAMissingUsing_NamesTheUsingsParameterAndTheRetryToken` and
  `…AddMember_DryRunForAMissingUsing_NamesTheUsingsParameterItWouldNeed`. Closes **I207**.
- Three token ratchets moved by the two new parameters, after the descriptions were cut back twice:
  the advertised `tools/list` payload budget 23 400 → 23 450 (**+26 measured**), the markup-narrowed
  surface 18 100 → 18 200, and `SKILL.md` 18 200 → 18 450. The first drafts cost **238** tokens on
  every request and **468** in every agent's context; what shipped costs 26 and ~250. The budgets are
  regression detectors, so they move only by what a genuinely wider surface costs — and the trimming
  pass is the reason the number is small.

## [0.32.0] - 2026-08-11

### Changed

- The advertised `tools/list` payload no longer carries the MCP SDK's serializer noise: a `"default": null`
  is dropped and a two-arm `["string", "null"]` type union is collapsed to its single real type, including
  inside an array parameter's `items`. Measured over the 87-tool surface, the payload fell from **23 613 to
  22 193 tokens (-1 420, -6.0 %)** on every request of every session, with no description reworded.
  Non-null defaults (`false`, `0`, `600`) are kept, and every parameter still binds an explicit `null`.
  Locked by `SchemaCensusE2ETests.NoAdvertisedSchema_CarriesANullDefaultOrANullTypeArm` and
  `TokenBudgetE2ETests.TheAdvertisedToolPayload_StaysWithinItsBudget` (I200).
- **BREAKING — the advertised tool set is now derived from the loaded workspace's own file kinds.**
  A solution holding no `.xaml`/`.axaml` no longer advertises the 13 `xaml_*` tools, one holding no
  `.razor`/`.cshtml` no longer advertises the 10 `razor_*`, and one holding no `.resx`/`.resw` no
  longer advertises the 8 `resx_*`. Measured on `fixtures/SelectionSolution`: **56 tools and 16 962
  tokens instead of 87 and 22 193 (-23.6 %)** on every request. Loading a second solution that does
  hold them re-advertises those families and sends `notifications/tools/list_changed`; a hidden tool
  still answers when called by name, and `workspace_status` prints `tools=<families> hidden`.
  `--tools all` / `TERSE_TOOLS=all` opts out and advertises everything, `--tools core` is unchanged,
  and an unrecognized `--tools` value now falls back to the derived surface rather than to everything.
  Locked by `MarkupProfileE2ETests` (I201).
- **`SKILL.md` enumerates the tool surface once, not twice.** The swap table and *The whole surface,
  by job* are merged into one job-keyed table carrying the replaced built-in as a column, so every
  tool appears in exactly one row; what is left of the second section is the behaviour a table cannot
  carry. The predicted 3 500-4 000 token saving is **refuted by measurement** — the two sections' bulk
  was non-duplicated behavioural prose, not a repeated enumeration, so the merge is size-neutral
  (68 971 -> 68 999 bytes, of which I201 added ~330). The durable value is the single enumeration plus
  two new census gates: `DocsCoverageE2ETests.TheShippedSkill_StaysWithinItsTokenBudget` caps the file
  at 17 600 tokens and `…EnumeratesEveryToolExactlyOnceInOneTable` fails when a tool no table row
  names (I202).

### Added

- **`read_text paths=[...]`** — up to 10 files in one response, each under its own path line with its
  own count and continuation note; a path that does not resolve is reported inline as `NOT_FOUND`
  instead of failing the call, and `maxChars` is a budget shared across the batch that names the entry
  it clipped. `path` is now optional and combines with `paths`, taken first. Measured over 1 538
  transcripts, `read_text` cost **667** adjacent same-tool round trips, 82.5 % of them independent and
  78 % spanning more than one file (I192).
- **`edit_text` entries may carry their own `path`** — one call now edits several files, grouped by
  file, one write and one answer line per file, at most 10 entries per file and 25 in total. Half of
  the 946 measured `edit_text` round-trip pairs spanned more than one file and could not be fused by
  the same-file `edits=` that already shipped (I193).
- **`write_text files=[{path,content}]`** — up to 10 files in one call, and **every `.cs` document
  among them goes through one compile gate**, so a type and the consumer it breaks land together
  instead of the first write being rolled back on its own. `path` is now optional; passing `files`
  together with a top-level `path`, `content` or `delete` is refused rather than silently dropping one
  (I194).
- **`run_tests projects=[...]`** — several test projects in one call, sharing one results directory and
  answering one merged verdict line. The timeout is now **per project** rather than a budget the batch
  shares, and any project that timed out is named in a `WARNING` instead of the merged run being
  reported as passed. At most 10 projects per call, refused by name, and the batch stops at the first
  timeout and names every project that produced no results - a single-invocation run says
  `this run timed out and produced no results` rather than claiming a batch it never had.
  `changed=true` is bounded the same way:
  when the change reaches more than 10 test projects it runs the whole solution once and says so,
  rather than paying a per-project timeout over an unbounded list (I195).
- **`diff_text paths=[...]` and `get_file_outline paths=[...]`** — both were measured 100 % multi-file.
  `diff_text` hands every entry to the same `git diff` as its own pathspec; `get_file_outline` renders
  one group per path and reports an unresolved path inline as `NOT_FOUND` (I196).
- **`get_file_outline contains=` and `get_type_outline contains=`** — keep only the members whose name
  matches, printed under their declaring type with an `N of M members` line so the omission is never
  silent (I206).
- **A same-tool repeat steer.** From the **third** consecutive call of one tool, the response gains one
  line — `3 read_text calls in a row - pass paths=[...] for the rest` — naming the plural parameter
  that tool actually declares, and nothing when it declares none or when the call already used it.
  The counter resets on any different tool. Census-gated by
  `SchemaCensusE2ETests.EveryToolWithAPluralParameter_IsKnownToTheRepeatSteerAndNoOtherIs`, which
  discovers the plural set from `tools/list` in both directions. This is the **single documented
  exception** to the one-line-success rule: a green `run_tests`, a `write_text` short form and an
  `edit_text` one-liner can now carry a second line, and `README.md`, `NUGET_README.md` and `SKILL.md`
  all say so. Because the line depends on call history, two responses of the same tool are no longer
  byte-comparable: the E2E harness's `CallAsync` strips it and `CallRawAsync` is what the three tests
  that assert the steer itself use, so no other test can become order-dependent on it — two did, and
  only on the macOS and ubuntu legs, where the test order differs (I198).
- **`doctor` prints the running server's assembly path and the one-shot probe command**, and `SKILL.md`
  now teaches that a claim about tool *behaviour* is proven against a freshly built `terse.dll` with
  `dotnet <path> call <tool> --workspace <solution> --json '{...}'` — 3 s against 13 s for the
  narrowest filtered E2E run (I205).
- **The E2E suite attributes its own wall clock.** `TerseServerProcess` counts server starts, start
  time, tool calls and call time, and reports them on process exit and from
  `BacklogClosureE2ETests.TheSuiteAttributesItsOwnWallClockToServerStartsAndToolCalls`, so the 884 s
  that `TerseSharp.E2ETests` costs is measured before anything is optimized (I186).

### Fixed

- **A `typeSymbolId` now resolves against types only.** `add_member`, `extract_interface`,
  `move_type_to_file` and `move_type_to_namespace` take a *containing type*, so a name that matches one
  type and five properties no longer answers `AmbiguousSymbol`; a name that matches no type at all says
  so and counts the non-type matches instead of hiding them (I204).
- **`replace_symbol` no longer re-indents a declaration read back from `get_symbol_source`.** The read
  dedents, the write landed the dedented text, and the continuation lines of an expression-bodied
  member ended up shifted left — invisible to `format`, to `analyze` and to the build, and caught only
  by a human reading the diff. The declaration text is now re-indented to the target's column before it
  is parsed, with the interior of every multi-line literal left untouched — in **every** member of a
  multi-member declaration, because the skip-set is built by tokenizing the whole declaration rather
  than only its first member (I188).
- **`terse call --json` binds camelCase arguments.** The one-shot probe deserialized with default,
  case-sensitive options, so `{"files":[{"path":…,"content":…}]}` — the casing the advertised schema
  and every example use — answered `'files' entry 1 carries no path` on a call that was correct.
- **`doctor` names the right assembly on Linux and macOS, and prints a probe command that runs.** The
  host check compared against `dotnet.exe`, so on any non-Windows runner it printed the muxer's path;
  and the command was prefixed with `dotnet` unconditionally, so under the apphost - which is what a
  `dotnet tool install -g` shim is, on every OS - the printed command died with
  `BadImageFormatException`. `InstallCommandE2ETests` now drives `doctor` through the apphost as well
  as through the muxer.

## [0.31.0] - 2026-08-11

> **Response formats changed.** `get_symbol_source` on a **type** id now answers `get_type_outline`'s
> payload plus a steer instead of the type's source (`verbose=true` restores it), `search_symbols`
> returns the production half plus one `N more in test projects - scope=test` line where it used to
> interleave both halves, and `workspace_status` gains a trailing `terse=<version>` line. An agent
> that parsed any of those three sees a different shape.

### Added

- **Every non-mutating tool declares `readOnlyHint`, and every deleting tool declares
  `destructiveHint`.** All 87 `[McpServerTool]` attributes carried no MCP annotation, and Claude Code
  gates parallel dispatch of MCP tools on `readOnlyHint`: a tool that omits it defaults to `false` and
  is dispatched serially. 46 read tools now carry `ReadOnly = true` and 9 deleting tools carry
  `Destructive = true`. `build`, `run_tests`, `rerun_failed`, `list_tests` and `gate` are deliberately
  **not** read-only — they run a build, and a build dispatched concurrently with an edit is a race,
  not a saving; `analyze` is not read-only either, because it records a per-scope diagnostic baseline
  that `sinceLast=true` reads back, so two parallel calls of the same scope would race it.
  Census-gated in both directions by
  `SchemaCensusE2ETests.EveryAdvertisedTool_IsClassifiedAndCarriesTheAnnotationItsClassDeclares`,
  which discovers every tool from `tools/list` and fails until it is classified read-only, destructive
  or mutating in `ToolCensus`. (I191)
- **`replace_symbol_body`, `replace_symbol` and `add_member` take `usings=`** — namespaces added to
  the file's using block, sorted System-first, inside the **same** compile-gated edit as the
  declaration. The commonest rollback class in this repo's own logs is a new body naming a type the
  file does not import: it used to cost a rejected edit, an `edit_text force=true` on the header and a
  `retryWith`. It is now one call. (I181)
- **`clean` takes `path=`** — a `.slnx`, `.sln`, `.slnf` or project file that is **not** loaded, swept
  from its own directory. Reproducing a cold build over a fixture no longer needs a `load_workspace`
  that makes every later un-hinted call ambiguous, and no longer needs the `rm -rf` this repo's own
  sessions kept falling back to. (I182)
- **`workspace_status` ends with `terse=<version>`, and `doctor` opens with a `version:` line.** The
  running binary is the installed tool, never the working tree, and until now nothing in the tool
  surface said which version answered — three documented sessions were spent arguing with a binary
  three releases old. (I183)

### Changed

- **`solution_projects` reads a `.slnf` solution filter.** The filter's `solution.projects[]` is
  parsed with `JsonDocument`; a `.slnf` whose JSON is malformed is refused by name with a remedy
  rather than answering `0 projects`. Each project is resolved against the directory of the filter's
  own `solution.path` and normalized to `/`, because a `.slnf` stores Windows-separated text and
  `Path.GetDirectoryName` is host-shaped: without that, the ubuntu and macOS legs answered a path
  that does not exist. `.slnf` is a solution file to `IsSolutionFile` again, so the capability the
  `path=` row claimed is real on all four advertised surfaces. (I190)
- **`search_symbols` answers the production half first and folds the test half to one line.** A common
  name used to return 21 records of which 20 were test declarations. The default now ranks `src` above
  `test`, keeps the production declarations and appends `N more in test projects - scope=test`; when
  only test projects match, they are still returned in full, and `scope=` is unchanged. Nothing is
  hidden silently — the count is always named. (I185)
- **`get_symbol_source` on a *type* id answers `get_type_outline`'s payload plus a steer**, instead of
  the whole class's source: `symbolIds=["ProjectTools"]` returned 176 lines where 15 were wanted.
  `verbose=true` opts back into the source, and a member id is unchanged. (I180)
- **A missing path is answered, not just refused.** `get_file_outline` and `read_text` on a path named
  after a type the workspace declares elsewhere now name the declaring file
  (`'Errors' is declared in src/TerseSharp.Core/Result.cs`), and `add_member path=` on a `.cs` file
  that does not exist yet names `write_text path=… force=true`. Neither sends the caller to
  `find_files`, which cannot find a type that does not name its file. (I184, I187)
- **Every plural parameter names itself imperatively in its tool description.** The position and mood
  of the mention measurably predicts adoption — `symbolIds`, named as an imperative in sentence two,
  reached 48 % of `get_symbol_source` calls, while `queries`, named as a statement of fact, sat at
  2.6 %. `get_symbol_source`, `search_text`, `search_regex` and `replace_symbol` now all read
  "Pass X to … . Replaces one call per …", census-gated by
  `SchemaCensusE2ETests.EveryToolWithAPluralParameter_NamesItImperativelyInItsDescription`. (I197)

### Fixed

- **`search_text`/`search_regex` `queries=[...]` no longer swallow the lines a multi-line entry
  spans.** The scan advanced past the end of the *match*, so the other entries' hits on the lines it
  covered were never emitted and the count line was short by them. It now resumes at the end of the
  line the match **starts** on, and a multi-line entry is reported once, at that line. The
  "keep the entries line-local" caveat is removed from all six surfaces. (I189)

## [0.30.0] - 2026-08-10

### Added

- **`search_text` and `search_regex` take `queries=[...]`** — up to 10 literals or expressions
  answered in **one** pass over the same file set, every record tagged `q1`..`qN` by the position of
  its query in the array. `query` and `queries` combine, `query` first; an 11th entry is refused
  naming the cap rather than truncated, and a blank entry is refused rather than matching everything.
  This closes the last question a shell `grep` with an alternation still answered better: an
  alternation returns one undifferentiated list, so the caller cannot tell which alternative produced
  which record — the measured symptom was a single `search_text` for a shared id prefix answering
  `60/82 matches truncated` with every record carrying the identical matched text, and a
  `Bash: grep -n` fallback for the eight ids that were actually wanted (**I175**).
  **No legend is echoed back**: `q1` is `queries[0]`, which the caller passed, so printing the map
  would be ceremony. A single-entry `queries` answer is byte-identical to the `query` form.
  The count line keeps its meaning — *matching lines, at most one per line* — so **a line matching
  several queries is one record carrying every matching tag**, comma-separated in query order
  (`q1,q3`). Without that, a tag missing from a shared line would read as "this literal is absent
  here", which is the false negative the review round caught before release.
  **Known limitation, documented on every surface:** keep the entries line-local. An entry that can
  match across a line break — a literal containing a newline, or `[\s\S]` / `(?s).` in a regex —
  consumes the lines its match spanned, so the other entries' hits on those lines are not reported
  and the count is short by them. Making the multi-query scan advance per line is a behaviour change
  and is tracked as an open backlog row rather than shipped unreviewed in this release.
- `RepeatQueryLatencyE2ETests`' whole-repository case warms up for three calls instead of two and
  takes six samples instead of five. A cold two-core Windows runner measured
  `11354, 4444, 6515, 86, 22` ms: the property the test exists to prove holds decisively — the
  settled calls are 86 ms and 22 ms against a 11 354 ms first call — but the third call is still
  inside the compilation-realization tail on a 4-project solution, which the one-project fixture
  never sees. The budget was widened where it was wrong rather than the run repeated until it passed.

- **`fixtures/UnloadableSolution`** — one project that loads and one the solution names but that does
  not exist — and `LoadFailureE2ETests`, so the load-failure rendering has a fixture that can actually
  fail it. No existing fixture reports a load failure: `BrokenSolution` loads cleanly and is broken at
  *compile* time.
- **`fixtures/SelectionSolution`** — one source project and two test projects, only one of which
  references it — and `ChangedTestSelectionE2ETests`. The **positive** path of `run_tests changed=true`,
  a selective run that genuinely skips a test project, had no end-to-end coverage: `FixtureSolution.slnx`
  holds one project and does not include `Fixture.Trading.Tests`, so every fixture selection fell back
  and the behaviour was covered only by five unit tests over a synthetic `AdhocWorkspace`. The new test
  edits the source project, runs `changed=true`, and asserts `total=1` of the fixture's two tests with
  the skipped project named; its control asserts `total=2` and the stated fallback reason when nothing
  changed. Adding the second test project to `FixtureSolution.slnx` instead was rejected: it moves
  `projects=1` to `projects=2` in five checked-in assertions plus the token budgets (**I173**).
- **`terse doctor` prints a `phases:` line** — `widest=<file> outlineMs= gateMs= diffMs=` — timing a
  **real** `get_file_outline`, a **real** `EditGate` dry-run compile gate and a **real** `git diff`
  spawn against the widest `.cs` document of the loaded solution. I161's `latency:` line measured
  workspace resolve+sync at **0.21 ms**, four orders of magnitude below the ~1.1 s per-call floor the
  transcripts show, and the transcript minima split cleanly on whether a tool does Roslyn or
  child-process work (`workspace_status` 9 ms and `find_files` 31 ms against `read_text` 1 118 ms,
  `get_file_outline` 1 214 ms, `edit_text` 1 269 ms, `diff_text` 1 292 ms). The new line attributes
  the remaining floor to the phase that actually holds it, so the next optimization is aimed rather
  than guessed (**I172**).
- **`solution_projects` takes `path=`** — a `.slnx` or `.sln` read directly, loaded or not.
  "Which projects does this solution contain?" had no cheap answer for an unloaded solution:
  establishing that `FixtureSolution.slnx` holds **one** project — and therefore that a
  just-written E2E test could never pass — took a failing E2E test, a failing unit test and a
  throwaway diagnostic test. Loading the fixture as a second workspace is the alternative, and it
  makes every un-hinted call in the session ambiguous. A path that is not a solution file, or that
  does not exist, is refused with a remedy rather than answering `0 projects` — including a `.slnf`
  solution filter, which is JSON and is not parsed yet, so it is refused by name instead of silently
  answering `0 projects`. `list_projects`
  now names this tool for the unloaded case (**I178**). A relative `path=` is resolved against the
  server's working directory rather than a workspace, so the answer **names the file it actually
  read** — with the header suppressed on a condensed success, a caller could otherwise not tell which
  of two same-named solutions answered. The echo reads `read  <path>`, not `outside-workspace`: the
  tool performs no containment check and a fixture solution normally lives *inside* the repository,
  so the tag would have been a claim the response cannot prove.
- `SolutionFile` reads the solution asynchronously — `XDocument.LoadAsync` over an
  `Asynchronous | SequentialScan` stream and `File.ReadAllLinesAsync` in place of `XDocument.Load`
  and `File.ReadLines`, with the cancellation token threaded from `solution_projects`,
  `solution_add_project` and `solution_remove_project`.

### Fixed

- **A qualified name whose member name saturated was refused, although the qualifier was exactly the
  narrowing information needed.** `get_symbol_source symbolId=DotnetRunner.Report` answered
  `name 'DotnetRunner.Report' matches more than 100 symbols, so it cannot be resolved safely` — for a
  private method of a named class — because the saturation cap was applied to the raw member-name
  search before the containing type was consulted, and the remedy then advised qualifying a name that
  already was. `Type.Member` now falls back to the members of the types called `Type`, which cannot
  saturate on a normal type name. A **bare** name that saturates is still refused, and the fallback
  itself refuses rather than resolving from a truncated set when the *type* name saturates too
  (**I176**).
- **The load-time MSBuild failures and warnings were absolute** — 36 876 and 17 643 characters in a
  measured week. `workspace_status verbose=true` and `load_workspace verbose=true` now print each
  message with the workspace root stripped, and an unattributed failure's group key is stripped too,
  so a failing project's path is re-usable as an argument like every other path in a response. I163
  relativised the build and test passthrough and stopped here because `LoadFailureSummary.Group`
  derives the project name from these strings: the stripping happens **after** grouping, and
  `Group_AttributesTheSameProject_WhetherTheMessageIsAbsoluteOrAlreadyRelativised` records what the
  check found — the parser reads the quoted `*proj` file name and is indifferent to the path shape,
  so the ordering is belt-and-braces rather than load-bearing (**I174**). The stripping matches on a
  **path boundary**: a root of `…/repo` leaves `…/repo2/App.csproj` alone instead of rewriting it to
  `2/App.csproj`, which a plain `string.Replace` did and which the review round caught.
- **`changedLines` was up to 27x too high on a large file.** A two-entry `edit_text` batch against
  `CHANGELOG.md` reported `changedLines=2426` for a change git measures at `+89 -1`. Two edits far
  apart leave a middle that the common prefix/suffix strip cannot shorten, its alignment matrix
  exceeds the 2 000 000-cell ceiling, and the whole middle was then emitted as **one** block — so
  both the count and the `verbose=true` hunk were wrong. Above the ceiling the diff now splits
  recursively on a line that occurs exactly once on each side, nearest the middle, and aligns each
  half; only a region with no such anchor, or more than 24 levels of splitting, still falls back to
  the single block. Measured on a 3 000-line file with two one-line edits 2 495 lines apart:
  **2 496 → 2**, and the diff carries two small hunks instead of one 2 496-line hunk. Under the
  condensed success response that count is the *only* evidence the caller gets, which is why a wrong
  one is a confident wrong answer (**I179**).
- **A rollback whose only fault is a missing using directive now names the namespace.** When every
  new error is `CS0246` or `CS0103` for a name the changed project resolves in exactly **one**
  namespace, the `remedy:` reads `add: using System.Collections.Immutable; then replay the rejected
  text with retryWith` (up to three namespaces, sorted). The candidate name is taken from the
  diagnostic and then **verified** against the project's own declarations, so a name that resolves
  nowhere, in two namespaces, or alongside a genuine regression produces no hint rather than a wrong
  one. The using is never added automatically: it edits a region the caller did not address, and an
  ambiguous type would make it a guess (**I177**).

## [0.29.0] - 2026-08-10

### Added

- `analyze changed=true` - the end-of-task shape - now names `gate` as the one-call form of the
  four-call sweep it belongs to. `gate` shipped in 0.27.0 to collapse
  `analyze` -> `format` -> `cleanup fix=all` -> `analyze`, and a one-week session scan then measured
  **356 `analyze` calls and zero `gate` calls**: the tool existed and was never discovered. The skill's
  Analyse section now leads with `gate` instead of listing it last (**I165**).
- `SKILL.md` states the parallel-call rule: independent tool calls belong in one assistant message,
  with the dependency carve-out spelled out. The same scan carried **17 567 tool calls and not one
  parallel message**, while 5 989 sat in runs of three or more consecutive calls of the same tool
  (**I166**).

- `terse doctor` gains a **`latency`** line: it runs a 20-call loop over the real request path and
  splits the per-call floor into `resolveMs` / `syncMs` / `actionMs`, so a latency claim is
  attributed before anything is optimized. It fails above a 100 ms resolve+sync floor.
  Measured on the freshly built 0.28.1-pre binary: `resolveMs=0.07 syncMs=0.14 actionMs=0.00` -
  **0.21 ms**, flat between a 1-project fixture and this 4-project / 308-document solution. That
  **refutes** the standing hypothesis behind the 1.1 s per-call floor seen in session transcripts:
  it is not `ResolveAsync` and not the `WorkspaceSync` drain, which short-circuits on an empty
  pending set (**I161**).

- `WorkspaceRegistryTests`' drop-counting tests pin the managed-heap figure they pass to
  `DropIdleCompilations` instead of inheriting the process's. `Releasable` swaps the caller's idle
  window for a **one-minute** minimum once the managed heap passes 2 GB, so a test asserting that a
  1-tick window drops exactly one workspace silently depended on how much memory every other test in
  the run happened to be holding. It went red on the macOS CI leg only, after this release added 29
  unit tests. The pressure semantics themselves are unchanged and still covered by their own test.
- `run_tests changed=true` shares **one** deadline across the projects it selects. `timeoutSeconds`
  is documented per call; running each selected project with the full timeout silently multiplied the
  ceiling by the number of projects, so eight projects turned a 600 s budget into 80 minutes. The
  loop now subtracts the elapsed time and stops when the budget is spent.
- **The guard routes instead of only refusing.** A `PreToolUse` denial now also returns
  `hookSpecificOutput.additionalContext` carrying the **complete replacement call, with the arguments
  filled in from the denied command** - `Call this instead: get_file_outline path="src/App/Order.cs"`,
  `changed_files`, `run_tests` - which Claude Code places beside the tool result. A
  `permissionDecisionReason` string alone is the weakest documented lever: negated instructions
  inverse-scale with model size (arXiv:2209.12711), adherence to an earlier-turn instruction decays
  0.877 -> 0.707 over three turns (arXiv:2410.15553), and restating it recovers only 15-20 %
  (arXiv:2505.06120) - measured here as 2 278 shell-text `Bash` calls surviving a guard that was
  installed and current all week. The routing is chosen from the file kind, so a `.xaml` read is
  routed to `xaml_outline` and a `.resx` read to `resx_get`, never to `get_file_outline`. The routing
  dispatches on the **file kind**, the same axis the deny reason already used: an earlier revision
  dispatched on the built-in's name, which made a `Grep` scoped to XAML route to `search_symbols`
  while its own reason named `xaml_find`, and made a denied `cat Foo.cs` route to
  `search_text query="cat Foo.cs"` - a call that returns nothing. Caught by the review round and
  covered by a test asserting the routing never contradicts the reason it ships with (**I170**).
- **`TERSE_GUARD_LOG=<path>` appends one JSON line per guard decision** - tool, verdict, routing,
  reason, `cwd`, `session_id` and `transcript_path`. Whether the 2 278 shell-text calls were denied
  and retried, allowed as out-of-workspace, never matched, or issued by a subagent that never saw the
  parent's `CLAUDE.md` is **not knowable from a transcript**, and each cause needs a different fix.
  The session and transcript fields are what split subagent traffic from the main thread. Opt-in and
  best-effort: a malformed payload still produces one line, and a write failure never changes the
  verdict (**I168**).
- `run_tests` and `list_tests` relativise the child-process output they pass through. A failed test
  run or listing rendered its error lines and its output tail with `root` hard-coded to
  `string.Empty`, so every MSBuild and VSTest path came back absolute - part of the 227 835
  characters of absolute path measured across `build`, `run_tests`, `workspace_status` and
  `load_workspace` in one week. Those two paths now carry the workspace root, so a failure's paths
  are workspace-relative and re-usable as arguments like every other record. The load-time MSBuild
  diagnostics of `workspace_status` and `load_workspace` are **not** covered - they are grouped by a
  parser that reads the absolute path - and are tracked as **I174** (**I163**).
- **`changed_files root=` and `diff_text root=`** answer about any absolute directory instead of the
  loaded workspace - a sibling worktree, another repository - tagged `outside-workspace`, exactly as
  `search_text root=` already worked. One week of sessions carried **420 `git` calls**, 112 of them
  `git -C <another worktree>`, precisely because the working tree of an unloaded directory had no
  tool. Loading each worktree is not the answer: `load_workspace` was measured at p50 52 s and about
  3 GB resident. `diff_symbols` deliberately does **not** take `root=` - mapping a hunk onto a
  declaration needs that directory's Roslyn compilation - and refuses by naming the two tools that
  can answer. The guard's `git status` and `git diff` deny reasons now name the `root=` form, so the
  denial finally carries a replacement for a directory that is not loaded (**I167**).
- **`run_tests changed=true`** runs only the test projects that transitively reference a project
  changed since the workspace loaded, and names both the projects it ran and the ones it skipped.
  `run_tests` was **15.99 h of the 34.5 h** of terse wall clock in a one-week scan - 751 calls,
  p50 34 433 ms - and 101 of those ran the whole solution with no filter. Selection is at
  **assembly** granularity, the level Microsoft ships TIA at, because static per-symbol selection is
  measured unsafe under reflection. It is **opt-in and fail-safe**: it falls back to the whole
  solution, naming the reason, when no document changed, when a changed file belongs to no project,
  or when no test project depends on the change - so it never silently runs less than it should, and
  the skipped set is always named. `project=` still outranks it. Each selected project runs into one
  shared TRX directory, so the existing per-project breakdown merges unchanged (**I164**).

### Changed

- **The `core` tool profile stays opt-in, and now says why.** Making it the default was implemented
  and then **reverted inside this release** on the evidence of a new census gate,
  `GuardProfileCoherenceE2ETests`: the guard names **33** tools the `core` subset does not advertise
  - every `xaml_*`, `resx_*` and `razor_*`, plus `cleanup`, `format`, `clean`, `gate`, `list_tests`,
  `rerun_failed`, `diff_text`, `rename_symbol` and `get_symbol`. The claim that a hidden tool "still
  answers when called by name" is true of the **server** and unproven of the **client**: an agent can
  only call what its tool list carries. Defaulting to `core` would therefore have made every guard
  denial on a XAML, Blazor or localized codebase point at a tool the agent cannot reach - the
  failure `CLAUDE.md` describes as "a guard that denies a command the server cannot answer", with the
  arrow reversed. The README, NUGET README and `SKILL.md` now state that limitation instead of
  claiming the profile hides nothing. Kept from the attempt: `ToolProfile.Resolve` takes the
  environment value as an explicit parameter, so 9 unit tests cover profile resolution without
  mutating process state; the E2E census fixture and `BuildWarningsE2ETests` start with
  `--tools all`; and `ToolListDiscoveryCensusTests` fails any E2E class that reads `tools/list` from
  a server it spawned without it - which immediately caught `BuildWarningsE2ETests`, whose build/test
  family had already shrunk from four tools to two (**I160**).

> **Response-format change (MAJOR under this project's rules; on `0.x` the MINOR segment carries it).**
> `search_text` and `search_regex` tag the response `HEURISTIC` once instead of every record.

- `search_text` and `search_regex` are documented to answer nothing but `HEURISTIC`, yet stamped
  `  HEURISTIC  ` into **every** record - 13 629 occurrences across 1 151 calls in a one-week
  session scan, on a tag that can only take one value. The tag is now a single note line and each
  record is `path:line  <payload>`. A tag the caller cannot act on is paid for and not acted on:
  the closest measured analogue, CrAM (arXiv:2406.11497), finds prompt-borne credibility labels
  yield only marginal gains and sometimes a drop. `EXACT`/`HEURISTIC` on the tools that genuinely
  answer both - `find_usages`, `xaml_*`, `resx_*`, `diff_symbols` - is unchanged (**I169**).

### Fixed

> **Response-format change (MAJOR under this project's rules; on `0.x` the MINOR segment carries it).**
> `gate`'s `analyzed=N` counts the documents in scope, not the diagnostics found before the fix steps.

- `gate` bound `analyzed=` to the **pre-fix diagnostic count**, so every clean scope answered
  `clean  analyzed=0 fixed=0 remaining=0` - byte-identical to a gate that had run over nothing, and
  read as exactly that twice in one session scan, including on an explicit `path=` naming a file
  `analyze` was answering about at the same moment. `analyzed=` now counts the documents the gate
  had in scope, so `analyzed=0` is unreachable and a clean verdict can never be mistaken for an
  empty run. The scoping half of the report is refuted and recorded: an explicit `path=` **was**
  gated, and a scope matching no document already answers `ERROR DocumentNotFound` /
  `ERROR Invalid` with a remedy rather than a verdict - now locked by its own test (**I171**).

> **Response-format change (MAJOR under this project's rules; on `0.x` the MINOR segment carries it).**
> `read_text` no longer calls a read `truncated` that it never clipped.

- `read_text` counted every bounded read against the **file's** line total, so a caller-chosen
  `startLine`/`endLine`, a `tail`, and a complete `section=` were all labelled
  `N/<file total> lines truncated` although nothing had been cut - measured on 1 771 of 2 320
  responses (76.3 %) in a one-week session scan, and on the shipped 0.28.0 an explicit
  `startLine=1 endLine=3` over a 237-line file answered `3/237 lines truncated`. The summary now
  counts against the lines that arrived when nothing was clipped, and against the file total only
  when the read was genuinely cut - so an unclipped read answers `3 lines`, and a clipped one still
  answers `2/237 lines truncated`. The file total stays available on the
  `next: startLine=N (total=T)` and past-the-end notes. This restores the invariant `SKILL.md`
  already documented - a truncation count is always real, and a read your own range ended says
  nothing (**I162**).

> **Response-format change (MAJOR under this project's rules; on `0.x` the MINOR segment carries it).**
> `changedLines` counts the lines that changed rather than the span between the first and the last
> change, and a diff is one `@@` hunk per change instead of one hunk spanning them all - so every
> mutating tool's count and every `dryRun`/`verbose` diff is both more accurate and much smaller. A
> `CompileRegression` names each rejected diagnostic's file **workspace-relative**, and `search_regex`
> no longer emits a record whose payload is empty. The tool surface goes from 86 to **87**: `gate`
> runs the mandated `analyze` -> `format` -> `cleanup` -> `analyze` sequence as one call and answers
> one verdict line - `clean` or `FAILED`, never a bare success line over a step that had something to
> say.

### Added

- **`gate` runs the end-of-task quality sequence as one call.** `analyze` at `info`, `format`,
  `cleanup fix=all`, then `analyze` again — the order this repo's own `CLAUDE.md` mandates — over the
  files changed since the workspace loaded, answering **one verdict line**
  (`clean  analyzed=N fixed=M remaining=0`) and, when it is not clean, only the diagnostics still
  unfixed. Never a diff. `path=` scopes it, `solution=true` gates every document, `dryRun=true` makes
  both write steps verify instead of write, and `verbose=true` adds each step's own report. Measured
  over one task: those four tools were called 6 times to gate 13 changes, always in that order —
  3 of every 4 calls on the end-of-task path. It deliberately does **not** fuse in `build` and
  `run_tests`: a test result read before its build is the previous binary's. The tool surface goes
  from 86 to **87**.
  Its verdict is `clean` or `FAILED` and it condenses to that one line **only** when every step was
  genuinely quiet: a `VERIFY_FAILED`, an `UNFIXED`, a rolled-back step or a file the run rewrote all
  keep the full report, because `FormatService` returns a failed verify inside a successful
  `Result` and a bare `clean` over one would be the confident wrong answer this project exists to
  prevent. `dryRun=true` reports `FAILED` when the tree would change - that is what a pre-push check
  is for. (I148)
- **`search_symbols` takes `scope=src` and `scope=test`**, keeping only the projects of that half
  (`TestScope`, the same src/test split `find_usages` already tags each usage with). Measured on this
  repo: `search_symbols query=Same kind=method` returned 28 declarations of which 26 were test
  methods, burying the one production `PathBoundary.SameFile` the question was about. An unknown
  value is refused naming the two it accepts, rather than silently searching everything. (I155)
- **`search_text` and `search_regex` take `matchesOnly=true`**, printing the matched span instead of
  the whole line the way `grep -o` does, and composing with `unique=true` to answer "which distinct
  values of this shape exist". Two calls in one session fell back to `Bash: grep -o` over an XML in
  the NuGet cache because a whole-line response returned ~40 lines to read 13 names. A match that is
  only whitespace still prints its line, so no record is ever empty. (I151)

### Fixed

- **A `CompileRegression` names each rejected diagnostic's file workspace-relative.** It printed the
  absolute path — `CS0103 C:\Users\...\src\TerseSharp.Core\GateHost.cs: ...` — while every other
  record in the surface goes through `PositionFormat.Relative`, so the one payload an agent reads on
  a failed edit was also the one it could not re-use as an argument. The same key backs the
  `dryRun` "would be rolled back" list and the `UNRESOLVED` list, so all three are relative now.
  (I147)
- **`search_regex` no longer emits a record with an empty payload.** A pattern that can start on the
  blank line above its content — `^\s*(public|internal|private)\s+…` — matched at the blank line,
  and the scanner then advanced past the line holding the match's *start*, so the same declaration
  was reported twice: once as `path:NN  HEURISTIC  ` with nothing after the tag, once for real. The
  matcher now returns the match's length, a hit is reported at the first line carrying its text, and
  the scan resumes after the line the match *ends* on. Measured on this repo's fixture: 66 records
  became 33, and half the response was the empty half. (I149)
- **An argument that fails to bind names the array parameter and quotes the offending text.**
  `replace_symbol symbolIds=[…] declarations=[…]` answered
  `JsonException: … Path: $ | LineNumber: 0 | BytePositionInLine: 9079` and then listed every accepted
  parameter — locating nothing in a 9 079-character argument. An `InvalidArgument` carrying a
  `JsonException` with a byte position now also names each array-schema parameter that was supplied
  and quotes the ~80 characters around that offset. (I150)
- **A `retryWith` token is bound to the workspace its edit was rejected in.** The token recorded no
  root, so replaying it with a different `workspace=` replayed the held declaration into the other
  worktree — and this tree keeps whole copies under `.claude/worktrees/agent-*`, where the same symbol
  id resolves in both. A replay that resolves elsewhere is now refused, naming both roots, before the
  symbol is looked up. Raised in the 0.27.0 review as a NIT and deferred, not refuted. (I152)
- **`terse guard` names the exact `cleanup` that verifies what a `dotnet format` sub-command checks.**
  `dotnet format analyzers` and `dotnet format style` were already denied, but with the generic
  "use format, cleanup fix=all, or cleanup verify=true" message — so the agent had to guess which mode
  matches, and `fix=all` is a superset that names files CI accepts. They now answer
  `cleanup fix=analyzers` / `cleanup verify=true fix=analyzers` and `cleanup fix=style` /
  `cleanup verify=true fix=style`, which verify **exactly** what those two commands check; a bare
  `dotnet format` still names the whitespace-and-cleanup pair.
- **`changedLines` counts the lines that changed, not the span between the first and last change,
  and a diff is now one hunk per change instead of one hunk spanning them all.** `UnifiedDiff` had no
  alignment step: it bracketed the edit with the common prefix and suffix and called everything
  between them changed. A three-line `edit_text edits=[...]` over `README.md` answered
  `changedLines=125` where git reports `+3 -3`, and `verbose=true` on it would have printed all 125
  lines as removed and all 125 as added. Line alignment is now a real LCS over the bracketed region
  (falling back to the old single block above 2 000 000 cells, so memory stays bounded on a huge
  rewrite), `changedLines` sums `max(removed, added)` per block, and `Between` emits one
  `@@ -a,b +c,d @@` hunk per block. This is a **response-format change**: every mutating tool's
  `changedLines`, and every `dryRun`/`verbose` diff, gets more accurate and much smaller. (I154)
- **`terse guard` no longer denies a git command aimed at a tree TerseSharp cannot answer for.**
  `git -C ../other-repo ls-files` was denied and pointed at `find_files tracked=true`, which answers
  about the **loaded workspace**, not about `<dir>` — a deny with no replacement. All three git rows
  now resolve the directory the command actually addresses — the `-C` target, then a directory
  operand, then the hook payload's `cwd` — and deny only when *that* sits under a
  `.sln`/`.slnx`/`.slnf`/`.csproj`. `git -C src status` inside the same tree is still denied. (I153)

## [0.28.0] - 2026-08-08

> **Reconstructed.** `v0.28.0` was tagged and released, its link definition was written, and this
> heading was not - the gap `ChangelogReferenceTests.EveryTag_HasAVersionHeading` now exists to catch.
> The entries below are the release's own commits, restored from `git log v0.27.0..v0.28.0`; they are
> a summary of what shipped, not the per-row detail the other sections carry.

### Added

- **`gate`** - the end-of-task quality sweep as one call: `analyze` at `info`, `format`,
  `cleanup fix=all` and `analyze` again, over the files changed since the workspace loaded, answering
  one verdict line instead of four responses.
- **`search_text`/`search_regex` `matchesOnly=true`** - print the matched span instead of the whole
  line, the way `grep -o` does, composing with `unique=true`.
- **`search_symbols scope=src|test`** - keep one half of the solution, so a name the tests declare
  dozens of times stops burying the single production declaration.

### Fixed

- **An honest diff.** `diff_symbols` and `diff_text` no longer report a hunk they could not map as if
  they had; the repeat-query latency oracle measures after the warm-up call rather than during it, and
  its settled-versus-cold comparison - which could not fail - was dropped.

## [0.27.0] - 2026-08-08

> **Response-format change (MAJOR under this project's rules; on `0.x` the MINOR segment carries it).**
> A successful edit no longer prints an `N files changed` line above its one-line-per-file answer —
> the lines are the count, and the removed line was 720 responses of ceremony including the
> ungrammatical `1 files`. It still prints for a `dryRun`, a `verbose` run, a rollback and a
> `0 files changed`. `workspace_status` and `load_workspace` now print the solution path
> **workspace-relative** instead of absolute. A clipped `.md` `read_text` gains a
> `headings=true`/`section=` steer, and a `load_workspace` gains a `compilations=cold` note whose
> counterpart, `compilations=realized in Nms`, is appended to the first semantic call that realizes
> them.

### Added

- **`get_symbol_source`, `get_symbol` and `get_type_outline` take `path=`**, resolving the name inside
  that file first and only falling back to the solution when the file holds no match. A member name an
  outline has just printed — `TestResultParser.Parse`, `SymbolReference.Parse`, `DotnetRunner.Report` —
  could still answer `SaturatedName` or `AmbiguousSymbol` solution-wide, costing one refused call plus a
  retry with the full documentation id; the file the outline named is the disambiguator, so it is now an
  argument. A `path=` that names no document of the workspace answers `DocumentNotFound` rather than
  being ignored, and `symbolIds=` scopes every id in the batch. (I134)
- **`changed_files` takes `exclude=`**, a glob applied after `path=` has selected, exactly as
  `search_text` and `search_regex` already have one. On this shared tree 27 of 63 rows were another
  session's untracked `.research/**` and `.serena/**` notes and every call paid for them; `path=`
  enumerates what you want, and the set of another session's files is not knowable in advance. An
  excluded file is not counted, so the summary reports what the listing actually holds. (I135)

- **`find_files` takes `tracked=true`**, listing only the files git tracks, answered from
  `git ls-files --cached` through the existing `GitRunner`. Nothing answered "which files does git
  track under this path", so picking a checked-in fixture to mutate cost a `Bash: git ls-files | grep`
  fallback — `find_files` lists what is on disk and `changed_files` lists only what changed.
  `.gitignore` was refuted as a source: it answers ignoring, not tracking, and a file can be untracked
  without being ignored. A bare `git ls-files` is now denied by `terse guard`; every flagged form
  (`--others`, `--deleted`, `-z`) is left alone, because those are not replaced. (I137)
- **The one-off cost of realizing a solution's compilations is now attributed to the call that pays
  it.** `load_workspace` ends with `compilations=cold - the first semantic call realizes them and pays
  for it once` while nothing is realized, and the first semantic call that does realize them appends
  `compilations=realized in Nms (once per load, not per call)`. Measured at 7 414 ms on this repo's 301
  documents with no response saying why, which is exactly how a per-call latency claim was
  mis-diagnosed from transcript timestamps. Both notes are proven, not assumed: the state is read from
  Roslyn's non-forcing `Project.TryGetCompilation`, so the note appears only when the call really moved
  the workspace from cold to realized, and never on an `ERROR`. Pre-warming at load was refuted — it
  moves the cost to where the agent can attribute it even less, and charges workspaces whose semantic
  tools are never called. (I138)
- **`terse serve --tools core` advertises a 21-tool subset instead of all 86** (`TERSE_TOOLS=core` does
  the same). The full surface is attached to every request — 3 365 479 B, about 842 000 tokens, across
  216 records in one measured week — and a catalogue this size is past every published inflection
  point for tool-selection accuracy. **Only the advertised list shrinks: every hidden tool still
  answers when called by name**, so nothing is lost, and `workspace_status` says
  `tools=core - 21 advertised; every other tool still answers when called by name` so the profile is
  never invisible. Deleting tools and shortening `[Description]` text were both refuted — every tool is
  census-gated and used, and description quality is the opposite of the measured lever.
  `ToolCensusE2ETests.EveryToolInTheCoreProfile_IsAToolTheServerAdvertises` fails if the profile ever
  names a tool the server does not advertise. (I140)
- **`edit_text` takes `edits=[{oldText,newText,section,occurrence}, ...]`**, applying several edits to
  the SAME file in order as one write. Measured at 2 033 calls over 162 transcripts, 1 189 of them
  inside runs of three or more consecutive calls (longest run 26) and 952 of 1 811 adjacent pairs
  addressing the same path, each re-sending 847 characters of argument framing. **An entry whose anchor
  fails is reported on its own line with its error code and remedy and the rest still land** — a
  whole-call failure on one bad anchor was refuted, an agent recovers 37 points worse from it — and
  the response then keeps its full form because a partial result is a caveat. Capped at 10, because
  batched-item accuracy falls off past about six; a batch spanning several files was refused outright.
  `newText` is now optional, since `edits=` carries it. (I141)
- **A `CompileRegression` now hands back a `retryWith` token instead of discarding the declaration it
  rejected.** 152 rollbacks in one measured window (`replace_symbol` 91, `add_member` 29, `write_text`
  14, `replace_symbol_body` 10, `delete_symbol` 3) each threw away an average 870 characters of input
  that the retry then re-sent. The rejection line now ends `retryWith=r3  the rejected text is held`,
  and `replace_symbol`, `replace_symbol_body` and `add_member` take `retryWith=`, replaying the held
  targets and declarations — including a multi-file `symbolIds`/`declarations` batch — under whatever
  flags the retry passes (`allowErrors=true`, `dryRun=true`, or nothing, after the missing callee has
  been added). The server holds the last 8 rejections of the process; a token it no longer holds
  answers `retryWith=… names no held rejection of <tool>` rather than silently editing with an empty
  declaration. Auto-applying the rejected edit was refused: `CS0103` is as often a genuine typo as a
  symbol you are about to add. (I142)

### Changed

- **`SKILL.md` leads with the positive routing table; the prohibition list moved below it.** The skill
  is ~13 000 tokens loaded whole into an agent's context and opened with a forbidden list — the form
  measured to decay, from 73 % compliance at turn 5 to 33 % at turn 16, while commission constraints
  hold at 100 % (arXiv:2604.20911, 4 416 trials, 12 models, decay induced by adding MCP tool schemas
  to context). Nothing was deleted: the whole hard gate, its banned reasoning and its tripwires are
  intact, they now follow the table they are about. Shortening the file was refuted — instruction-file
  size is an affirmative null over 1 650 sessions (arXiv:2605.10039). (I144)
- **A clipped `.md` read now steers to `headings=true` and `section=` beside `next: startLine=`**, the
  way a clipped `.cs` read already steers to `get_file_outline`. 441 `read_text` responses truncated in
  one window (`.cs` 290, `.md` 149) at a mean overflow of 79.3 %, with 165 repeat reads of a path
  already truncated once — an agent paging a document the heading map would have answered in one call.
  Raising the default `maxChars` was refuted: a 79.3 % mean overflow means a bigger cap would not close
  it. (I145)
- **Three framing residues, each below the individual floor, removed as one family (~20 000 tokens per
  week combined).** `workspace_status` and `load_workspace` printed the **absolute** solution path
  (116 and 55 responses) where the workspace is its own root — it is now workspace-relative, so a
  solution at the root prints its file name and `verbose=true` still echoes the full path. The
  redundant `N files changed` line above a one-line-per-file answer is gone (720 occurrences across
  `replace_symbol`, `add_member`, `replace_symbol_body` and `delete_symbol`, including the
  ungrammatical `1 files`); it still prints whenever the answer is not condensed — a `dryRun`, a
  `verbose`, a rollback, or `0 files changed`. And `edit_text`'s multi-match refusal now lists the
  candidate lines (`occurrence=1  line 12: …`, up to five), so `occurrence=` can be picked without a
  re-read — 65 of 2 033 `edit_text` calls hit that refusal and 76 immediate retries followed. (I146)
- **`unload_workspace` resolves the short solution name the other tools print.** Making the path
  relative (I146) would otherwise have handed the agent a value that `Path.GetFullPath` resolves
  against the server's working directory — on a tree with agent worktrees, `TerseSharp.slnx` would
  have unloaded the wrong workspace and reported `unloaded`. It now matches the target against every
  loaded workspace's absolute path **and** its printed short form, and refuses when two of them answer
  to the same name rather than picking. `list_workspaces` keeps the absolute path, because that is the
  value `unload_workspace` documents.

### Fixed

- **`doctor` no longer reports a never-installed asset as `OK`.** `AssetState.Stale` was
  `(SkillInstalled && !SkillCurrent) || (GuardInstalled && !GuardCurrent)`, so a **missing** asset was
  not stale and the `run: terse install --skill --guard` remedy never fired: `OK assets: skill=current
  guard=absent`. The guard was absent on one machine for a week while built-ins were 29 % of 19 432
  tool calls — it would have denied 3 040 shell text invocations, 503 `git status`/`git diff`, 195
  `dotnet format`/`build`/`test` and 159 `Read` calls on `.cs`-family paths (~107 000 tokens). The
  property is now `NeedsInstall` and is true for any asset that is missing **or** out of date, and
  `ClientRegistrarTests.NeedsInstall_IsTrueForEveryAssetKindThatIsMissingOrStale` discovers the asset
  kinds from `AssetState`'s own constructor, so a kind added later cannot be silently absent. Observed
  red on the old expression (`SkillInstalled`), then green. (I139)
- **A `.cs` write is compile-gated against the workspace as it is now, not as it was.** `write_text`,
  `edit_text` and a `.cs` delete ran with `semantic: false`, so the pending notice for a file an earlier
  `write_text` had just created was never drained: overwriting an existing document that referenced it
  answered `CS0103`/`CS0246` and rolled the whole write back, and two interdependent new files could not
  be created in either order without `allowErrors: true`. Those three tools now synchronise first when
  the target is C#; a non-`.cs` write is unchanged and still pays no sync. Reproduced by
  `WriteText_OverAKnownFileReferencingAFileJustCreated_IsNotRolledBack`, observed red with the exact
  `CS0103 … was rolled back` of the report, then green. (I136)

## [0.26.0] - 2026-08-08

> **Response-format change (MAJOR under this project's rules; on `0.x` the MINOR segment carries it).**
> `read_text` on a `.cs` path asked for whole — no `startLine`, `endLine`, `tail`, `section` or
> `verbose` — now answers that file's **outline** plus a steer instead of its text. Whole-file `.cs`
> reads were 71.2 % of all `read_text` output and 32 % of every character this server has ever
> returned; an outline is 32 % of the same file's tokens. Pass `verbose=true`, or any line range, to
> get the text. A second format change: `TextCompressor.Source` no longer drops blank lines or strips
> trailing whitespace, so a source payload is dedented and otherwise returned exactly as written.

### Added

- **`replace_symbol` applies edits to several files as ONE compile-gated edit.** Pass `symbolIds` and
  `declarations` — one declaration per symbol, paired positionally — and a signature change lands
  together with the callers it breaks, in however many files they live in and several per file. This
  was the repo's most common rejection class: a signature change whose callers live in another
  project always cost one `CompileRegression` plus a retry with `allowErrors: true`, paying the
  rejected call *and* the whole declaration payload, six times in one measured run. Capped at 20
  edits; unpaired arrays are refused naming both counts, and two edits where one declaration contains
  the other are refused **in either order** rather than silently dropping the inner one.
  `Errors.CompileRegression`'s remedy now names the batch. (I122)
- **`get_symbol_source` takes `comments=false`**, dropping doc comments and inline comments through a
  Roslyn rewriter. A comment on its own line goes with its indent and its newline, so no blank line is
  left behind; a comment sitting between two tokens leaves exactly one space, so the stripped source
  never joins `return`/*c*/`value` into `returnvalue`. Worth about a tenth of the response on a documented codebase and nothing on one that
  carries no comments — which is why it is opt-in and never a default. (I128)
- **`get_file_outline` and `get_type_outline` take `parameterNames=false`**, printing parameter types
  without their names. Measured at about an eighth of an outline's tokens, and every overload is still
  told apart. (I129)
- **`find_files` accepts `query` as an alias of `glob`**, because `search_text` spells the same idea
  `query`; the blank-glob remedy now names all three spellings. (I131)
- **`run_tests` reports per-project counts on a multi-project run.** The green one-liner and the full
  report gain `Name:total/durationMs` per project, so "which tier is slow" no longer costs a second
  full run. A single-project run is byte-for-byte unchanged. The assembly name is split from the
  `.trx`'s `codeBase` on both separators rather than by the host's `Path` API, because a `.trx` is
  written by whichever machine ran the tests. (I125)
- **`diff_symbols` ends with the exact `diff_text path=…` call** for the hunks it could only map
  `HEURISTIC`, capped at three paths. (I126)

### Changed

- **`read_text` on a whole `.cs` file answers the outline plus a steer — a response-format change.**
  Any line range, `tail`, `section` or `verbose=true` still returns the text, and a `.cs` file that is
  not a workspace document falls through to the text unchanged. (I133)
- **`TextCompressor.Source` only dedents — a response-format change.** Blank lines and trailing
  whitespace now survive in every source payload. The blank-line squeeze saved 104 tokens of 308 980
  (0.03 %) across this repo's 283 `.cs` files, because BPE already folds `\n\n`, and it was the one
  branch that rewrote payload text and could corrupt a raw-string literal. The dedent, worth 18–31 %
  at member scope, is untouched. (I127)
- **An argument a tool does not declare is now rejected instead of silently ignored.**
  `ToolArgumentFilter` compares the supplied argument names against the advertised schema before
  dispatch and answers `ERROR InvalidArgument: <tool> rejected the call: unrecognized <names>` with
  every accepted spelling and the tool's worked example. Before this,
  `find_files {"pattern":"*.cs","max_results":3}` returned all 19 files — a confidently wrong answer
  the agent could not detect. `Errors.Blank` also names a parameter's aliases now. (I130, I131)
- **`diff_text`'s description states what it costs and how to bound it** rather than telling the agent
  not to call it, and opens with `Replaces Bash git diff`. A discouraged tool measures as a missing
  tool, and the missing tool was answered by the shell. (I126)

### Fixed

- **`replace_symbol_body` no longer eats the blank line after the member.** `WithBody` and
  `WithExpression` discarded the replaced node's trailing trivia — `.WithSemicolonToken(default)` and
  a freshly created semicolon token both drop it — so a body edit that should have been byte-identical
  dirtied the file. A no-op body edit now answers `0 files changed` with the identical-content note.
  `replace_symbol` was never affected. (I123)
- **A symbol id that arrives HTML-escaped now resolves.** `SymbolLookup.ResolveAsync` decodes
  `&lt;`/`&gt;`/`&amp;` before parsing, so a generic member id copied out of a rendered response no
  longer costs a retry. The decode is skipped when the text carries no `&`. (I124)

## [0.25.0] - 2026-08-08

> **Response-format change (MAJOR under this project's rules; on `0.x` the MINOR segment carries it).**
> `read_text` now clips at 40 960 characters unless `maxChars` says otherwise — the old default of
> 131 072 sat above what an agent client will inline, so a whole-file read of a large document was
> spilled to a file and answered nothing. A clipped read names `next: startLine=` exactly as before,
> and an explicit `maxChars` is honoured up to the unchanged 131 072 ceiling.

### Changed

- **`read_text` clips at 40 960 characters by default instead of 131 072 — a response-format change.**
  The old default sat above what an agent client will inline, so a whole-file read of a large document
  was written to a `tool-results/*.json` on disk and answered nothing: `IMPROVEMENTS.md` at 102 KB cost
  one persisted read plus four range reads to recover the same text. An unset `maxChars` now uses
  `FileService.DefaultResponseCharacters` (40 960) and the clip names `next: startLine=` as it always
  did; an explicit `maxChars` is still honoured up to the unchanged 131 072 ceiling. Raise it when you
  genuinely need a large file whole. (I119)
- **A mutating tool that changed nothing now says so.** `EditGate` emits
  `NOTE no change - the result is identical to what is already there` whenever it produced 0 diffs, so
  `0 files changed` is no longer byte-identical to the silent-drop failure. Covers every edit,
  refactor, `write_text`, rename and format path. (I112)
- **`changed_files` takes `path=`**, the same pathspec `diff_symbols` and `diff_text` accept, applied to
  both `git diff` calls and to the untracked `ls-files`. On a tree shared with other sessions this is
  the difference between reading your own change set and everybody's; the truncation steer now names
  it. (I108)
- **The still-locked build note names its holders instead of ruling out the workspace.** It used to
  assert "this is not the workspace" — and in the observed case it was: an MSBuild `BuildHost` spawned
  out of the tree's own `bin/` by an earlier terse load. The note now rules out only the shadow-copied
  analyzer and generator set, and appends one `holder pid=<n> <name> startedUtc=<utc> - <kind>` line per
  process the build named, classified as this terse server, an MSBuild or BuildHost, a live `testhost`
  to wait for rather than stop, a bare `dotnet` host, or a pid already gone. (I109, I111)
- **`analyze` / `format` / `cleanup` with `changed=true` keep their change set across the
  unload-and-reload that `build` and `run_tests` perform on a locked output.** The change epoch moved
  from `LoadedUtc` to a new `LoadedWorkspace.ChangedSinceUtc`, which `WorkspaceRegistry` carries across
  an `Unload(reclaim: false)` and drops on a deliberate unload, so a fresh load still starts fresh.
  Previously the first analyze after a build answered `no document under that scope was modified`,
  which reads as "your files are clean". (I110)
- `IMPROVEMENTS.md` is now two tables and nothing else — `## Open` (Finding, Tool, Proposed change,
  Expected saving, **Rejected**) and `## Closed` (Finding, Tool, Change, Outcome). The five per-task
  review narratives, the notes blocks and the separate "Known limitations" section are folded into
  rows; every row is one line. 380 lines → 177. The shape is a hard gate in `CLAUDE.md`, census-gated
  by `BacklogShapeTests`, which fails on any extra heading at any level, on any non-blank line that is
  not a heading or a table row, on a missing column header, and on a row whose cell count does not
  match its own table's header.

### Added

- **`terse call <tool> --workspace <path> --json '{...}'`** — call one MCP tool of this binary from the
  shell and print its response. A claim about a freshly built `terse` used to mean hand-writing four
  JSON-RPC frames into a pipe, and a probe that skipped `--workspace` answered about an auto-discovered
  solution instead of the one under test. The verb resolves the tool by its advertised name, builds the
  same `ToolContext`, loads the named workspace explicitly, binds arguments by name, and answers an
  unknown tool, unparsable `--json` or a missing required argument as a structured `ERROR` with a
  `remedy:`. (I115)
- **`find_files stamps=true`** appends each listed file's UTC last-write time and byte length, so
  "when was this written, and how big is it?" no longer costs three shell calls. (I106)
- **`search_text` and `search_regex` take `exclude=`**, a glob applied after `glob=` has selected, for
  the folder a positive glob cannot leave out. Measured at ~900 of 1 500 tokens on one call. (I117)
- **`edit_text` takes `occurrence=N`**, which picks the Nth match of a deliberately repeated `oldText`
  instead of forcing you to lengthen the anchor on a file of near-identical rows. The ambiguous-match
  remedy now offers `occurrence=1..N`, and an out-of-range value names the range it could have picked.
  (I120)

### Fixed

- **A file another process holds open no longer aborts the whole workspace sync.** The drain's read is
  `FileShare.Read`, so an editor save mid-drain threw and `DrainAsync` abandoned every path it had
  taken, answering `ERROR Internal IOException`. Only the failing path is re-queued now; the rest of
  the drain lands, and the next sync absorbs the re-queued file. (I105)
- **`write_text` no longer stamps a UTF-8 byte-order mark onto a `.cs` file that had none.** The
  compile-gated path built its `SourceText` with `Encoding.UTF8`, which carries a BOM; it now uses the
  document's own encoding, falling back to `AtomicWrite.EncodingOf`, as `EditGate` already did. The
  symptom was a phantom first-line diff on every `write_text` over an existing file. (I118)
- **`edit_text` explains an `oldText` that only matches once indentation is ignored.** Pasting a
  `get_symbol_source` payload back as an anchor could not work — that output is dedented and
  blank-stripped — and the two texts look identical in a transcript. The 0-match remedy now detects the
  case and steers to `replace_symbol_body` / `replace_symbol` / `read_text verbose=true`. (I107)
- **The guard is no longer defeated by a quote, an env prefix or a sub-shell.** `"git" diff`,
  `GIT_PAGER=cat git diff`, `(git status)`, `"dotnet" build` and `LC_ALL=C grep …` were all allowed
  because the driver was read from the raw first token. Leading `NAME=value` assignments are skipped,
  a `$(…)` command substitution is opened, and every token is stripped of quotes, backticks, parens
  and braces before the driver is taken — so `$(git status)` and `FILES=$(git diff --name-only)` are
  denied too;
  `git log`/`commit`/`push` and `dotnet restore`/`pack` behind the same prefixes stay allowed. The
  census also refuses a `Replaces Bash …` command that does not start with a known driver, so it can no
  longer enrol prose. (I113)
- **The E2E poll loops report what they observed.** `UpdateE2ETests` gave up after a hard-coded 600
  attempts and said only that it gave up; both loops now run against a wall-clock budget and name the
  attempt count, the elapsed time and the last response. The 17 MB `search_text` test waits for the file
  to reach the workspace file index before asserting, and the `resx_set` entries test asserts the tool
  reported a write before reading the file. Separately, `TemporarySolution` no longer copies
  `AtomicWrite`'s transient `*.terse-<pid>.tmp` files out of the shared fixture — it reuses the
  product's own `WorkspaceFiles.IsTemporary` — which is what made a macOS CI leg die with
  `The process cannot access the file … Scratch.fr.resx.terse-5083.tmp` on a change that touched only
  a markdown file. (I121)

## [0.24.0] - 2026-08-07

### Changed

- **The guard denies `git status` and `git diff`, and tells the agent not to retry them in `Bash`.**
  The working tree has been served by `changed_files`, `diff_symbols` and `diff_text` since 0.16.0,
  but `terse guard` still waved every `git status --porcelain` and `git diff main...HEAD` through, so
  the most expensive answer in a session stayed one keystroke away. Both are now denied in every flag
  and `-C` form — `git -C src status`, `cd src && git diff`, `git diff --cached` — and the denial names
  `changed_files` for a status and `diff_symbols, then diff_text` for a diff. The two rows are
  **scoped to a .NET tree**: the hook is installed user-wide, so the denial fires only when the
  payload's `cwd` sits at or below a `.sln`/`.slnx`/`.slnf`/`.csproj`/`.fsproj`/`.vbproj` — in a
  repository TerseSharp does not serve, `changed_files` cannot answer and `git status` stays allowed.
  Git **history** and
  index/history mutation stay allowed, because nothing here replaces them: `log`, `blame`, `show`,
  `difftool`, `add`, `commit`, `push`, `stash`. Every denial of a command a tool replaces now closes
  with `Remember it: do not run this in Bash again - the tool answers it.`
- **`dotnet watch build` and `dotnet watch test` are denied too.** The subcommand scan stopped at
  `watch` and let the wrapped verb through, so the one shell form that rebuilds and re-tests on every
  keystroke was the one the guard allowed. The scan skips a `watch` option's value and stops at `--`,
  so `dotnet watch run --launch-profile test` and `dotnet watch run -- test` are still the app, not a
  test run. `dotnet watch run`, `dotnet build-server` and the rest of the unreplaced CLI stay allowed.
- **`diff_symbols` now says `Replaces Bash git diff`** instead of "Replaces reading a raw git diff",
  which is what enrols it in the new census gate below.

### Added

- **A census gate that fails when a tool replaces a shell command the guard still allows.**
  `ToolCensusE2ETests.EveryToolThatAdvertisesItReplacesAShellCommand_IsDeniedByTheGuard` reads
  `tools/list`, extracts every command from a description opening with `Replaces Bash …`, and asserts
  `ToolGuard` denies each one. Nothing is enrolled by hand, so a tool added later is covered
  automatically, and the discovered set is ratcheted (`ToolCensus.MinShellReplacements`) so a
  description that loses the prefix fails the gate instead of silently un-enrolling the tool.
  `CLAUDE.md` now carries the matching hard gate: a tool that replaces a built-in
  ships with its guard row, its two-direction `ToolGuardTests` cases and its docs, in the same commit.
- **`build`, `run_tests`, `rerun_failed` and `list_tests` take `properties`** — MSBuild properties,
  each written `Name=Value` and passed through as one `-p:Name=Value`, applied after `-c` and `-f`.
  A project that only builds with `-p:NativeAppHostEnabled=false` was reachable by no tool, so the
  whole build step fell back to `Bash`. An entry that is not `Name=Value` — including one that looks
  like a CLI flag — is refused before any process starts, with an `ERROR InvalidArgument` whose
  `remedy:` names a valid entry, and `rerun_failed` reuses the properties of the run that produced
  the failures the same way
  it reuses its configuration and target framework.

### Fixed

- **`build` and `run_tests` no longer leak this process's MSBuild instance into the `dotnet` child**
  — the fix for `MSB4237: The SDK resolver type "NuGetSdkResolver" failed to load. Could not load
  file or assembly 'System.Runtime, Version=10.0.0.0'` on every solution whose `global.json` pins a
  pre-net10 SDK. `MSBuildLocator.RegisterInstance` writes `MSBUILD_EXE_PATH`, `MSBuildExtensionsPath`
  and `MSBuildSDKsPath` into the server's own environment; `ChildProcess` passed them on, so the
  child muxer honoured `global.json`, loaded the pinned SDK's MSBuild, and was then pointed at the
  net10 SDK's resolvers and tasks. Measured on a project pinned to `6.0.100 rollForward=disable`:
  `MSBUILD_EXE_PATH` alone reproduces MSB4237 byte for byte and `MSBuildSDKsPath` alone gives MSB4062,
  while the same directory restores cleanly from a shell. All three are now removed from every child
  the server starts — `build`, `run_tests`, `rerun_failed`, `list_tests` and the git runner alike.
  `ChildProcessTests` asserts the scrub removes exactly those three from a child's environment and
  leaves every other variable inherited, and — because a hand-written list in one project cannot see
  a change in another — a census assertion registers `MSBuildLocator` and fails if any other
  `MSBuild`-prefixed variable **whose value names a directory** is set in the process without being
  scrubbed.
- **The sync no longer records a file as absorbed on a stamp it never read** (I96). `Settle` stamped
  every drained path from a *fresh* `FileStamp.Of`, so a write landing between the merge and the
  settle — a window spanning the remaining merges and `AdoptAsync` — was recorded as absorbed while
  the solution held the previous content, permanently, until a later write changed the file's length
  or mtime. `MergeAsync` now records only the stamp it read, and only when that stamp is unchanged
  after the read; `Settle` no longer restamps a code path at all; and a drain that throws forgets the
  stamps it took. `AbsorbAsync` also re-checks every changed path immediately before adopting: since
  Roslyn's `TryApplyChanges` **writes the absorbed text back to disk**, adopting a stale read would
  have reverted a concurrent external edit. Regression test: `WorkspaceSyncTests
  .SyncAsync_ForAWriteLandingDuringTheDrain_StillAbsorbsItOnTheNextSync`, observed red before the fix.
- **The first external edit to a file Roslyn has not materialized now moves the code generation**
  (I97). `MSBuildWorkspace` attaches a lazy `FileTextLoader`, so `ReplaceAsync` compared the same
  post-edit disk bytes on both sides and reported no change. A document whose text was never
  materialized cannot be *proved* unchanged, so it is now counted as changed — without calling
  `WithDocumentText`, which would make Roslyn rewrite the file and move its mtime.
  `SyncAsync_ForAnExternalEditBeforeTheTextIsMaterialised_NeverRewritesTheFile` locks that down.
- **`write_text` no longer promises freshness it cannot deliver across processes** (I101). Its
  description scoped the "visible to every semantic tool on the next call, with no reload" guarantee
  to the workspace that performed the write, and says that another loaded workspace, or another
  `terse` process, picks the write up through its own watcher.

### Added

- **`doctor` lists the live `terse` and `testhost` processes** (I100) — pid, resident megabytes and
  start time — because a stale one holds the built binaries and makes a build silently no-op and a
  test run report the previous binary's result. This was the last non-git `Bash` fallback measured in
  the census-gate task.
- **A rejected call carries a worked example of the tool it named** (I98). `ToolExamples` ships one
  known-good call for the twelve tools whose valid arguments are not derivable from the schema — the
  ten `razor_*` tools and `package_add`/`package_remove` — and `ToolArgumentFilter` appends it to the
  `remedy:` line, so one deliberate empty call replaces reading a test file for a working argument
  set. Census-gated in both directions by `ToolCensusE2ETests`.
- **`read_text` says when `startLine` is past the last line** (I102) — `startLine=N is past the last
  line (total=T)` — instead of an empty payload that reads like an empty file.

### Changed

- **A capped listing whose overflow fits a 10 % slack returns the whole list** (I99) instead of a
  steer the caller immediately spends a second call on: `find_files glob="tests/**/*.cs"` answered
  `100/108 files truncated - narrow with …` and cost a second, wider call for the last 8 names.
  `ResultCap.Shown(total, cap)` is now the one rule, applied by every capped listing tool —
  `find_files`, `search_text`, `search_regex`, `search_symbols`, `find_usages`,
  `find_implementations`, `find_registrations`, `list_endpoints`, `impact_of`, `diff_symbols`,
  `changed_files`, `analyze`, `get_diagnostics`, the `resx_*`, `xaml_*` and `razor_*` listings.
  A total beyond the slack still truncates and still steers.

- **`README.md` and `NUGET_README.md` are rewritten for a first-time reader** — 736 → 203 and
  359 → 131 lines. Install is the first section and is two commands; the savings table, the guard and
  the grouped tool list follow; the architecture diagram, the competitor comparison, the guard's
  full deny/allow matrix, the memory and freshness internals and the paste-ready hard-gate block are
  cut or folded into a `<details>`, because they answer questions a reader only has after installing.
  Both still name every advertised tool, which `DocsCoverageE2ETests` enforces from `tools/list`.
- **The git family is hard-gated in the docs that teach the agent, not only listed.** `SKILL.md`'s
  hard gate now states that `git status`, `git status --porcelain`, `git diff` and `git diff <ref>`
  are served by `changed_files`, `diff_symbols` and `diff_text` — running them in `Bash` is the same
  breach as `grep` — and that only git **history** (`log`, `blame`, `show <ref>:<path>`) and
  index/history mutation (`add`, `commit`, `push`) stay on the shell. The same rule is added to this
  repo's `CLAUDE.md` develop-with-TerseSharp gate, whose "`git` plumbing" exemption was wide enough to
  license the fallback the tools exist to remove.
- **`CLAUDE.md` is current** — the Core service list names the `Explore`, `Registration`, `CodeFix`,
  `Clean`, `DiffSymbol`, `Resx*` and `Razor*` services it had grown, the stale "83-tool surface" reads
  86, and the docs gate's README checklist names the sections the rewritten README actually has.

## [0.23.0] - 2026-08-07

**The census gaps are closed.** `CLAUDE.md` listed three "every X does Y" rules it stated as if
enforced and that nothing enforced — plus **I93**, the fourth. All four now discover their subject
from `tools/list`, so a tool added later cannot be exempt by default. No tool, parameter, default or
response format changed by that work: it is test and fixture only.

### Added

- **`ToolCensus`, one checked-in catalogue for every census exemption** (I93). Probes, exclusions,
  verdict prefixes and budget overrides are records that each carry a **written reason**, and
  `ToolCensusE2ETests.EveryExemptionCarriesAReasonAndTheSetOnlyEverShrinks` fails on an empty reason
  or on a set that grew past its `Max…` ratchet. `NoExemptionSurvivesTheToolItNames` fails on an
  exemption naming a tool the server no longer advertises.
- **A census for the no-header rule** (I93). `ToolCensusE2ETests.EveryAdvertisedTool_IsProbedOrExemptWithAWrittenReason`
  reads `tools/list` and fails on any advertised tool that has neither a probe nor a written
  exemption; the header assertion itself runs on a **success** response —
  `ToolHappyPathE2ETests` for the fixture-probed tools, `RazorToolsE2ETests.NoRazorTool_OpensItsResponseWithItsOwnName`
  for the ten Razor tools, and `ToolCensusE2ETests.EveryProcessSpawningTool_AnswersASuccessWithoutAHeaderAndWithinItsBudget`
  for `build`, `list_tests`, `run_tests` and `rerun_failed`. Four tools stay exempt with a reason and
  no success path on the fixture: `unload_workspace`, `undo_last_change`, `package_add`,
  `package_remove`. The census found one real case on its first run — `build ok  …` and
  `run_tests PASSED  …` do open with the tool's own name, deliberately, because those lines are a
  **verdict** and not a request echo; they are registered in `ToolCensus.VerdictPrefixed` and
  `EveryVerdictPrefixedTool_StillAnswersWithTheVerdictItIsExemptFor` proves the exemption is still
  spent on the shape it was granted for.
- **A census for the listing-tool token budget.** Three tests budget **every** read probe in the
  catalogue instead of four tools named by hand:
  `ToolCensusE2ETests.EveryProbedReadTool_StaysWithinItsTokenBudget` for the 42 fixture reads (it
  refuses to pass on fewer than 40), `EveryProcessSpawningTool_AnswersASuccessWithoutAHeaderAndWithinItsBudget`
  for the four process tools, and `RazorToolsE2ETests.EveryProbedRazorReadTool_StaysWithinItsTokenBudget`
  for the six Razor reads, which need the Razor fixture. `search_text` and `search_regex` legitimately
  exceed the 800-token read cap on a full default page of 100 matches, so they carry a reasoned,
  ratcheted override in `ToolCensus.BudgetOverrides`.
- **A census for warnings-behind-`verbose` on the build/test family.**
  `BuildWarningsE2ETests.TheBuildAndTestFamily_IsDiscoveredFromTheAdvertisedSurface` discovers the
  family as every advertised tool declaring **both** `configuration` and `targetFramework` — exactly
  `build`, `run_tests`, `rerun_failed`, `list_tests` — and
  `EveryBuildAndTestTool_HidesTheCompilerWarningsUnlessVerboseIsAsked` sweeps it.
- **`fixtures/WarningSolution` gains a test project**, `tests/Fixture.Warning.Tests`, so `run_tests`,
  `list_tests` and `rerun_failed` are covered against a solution that really compiles with warnings
  rather than only at the render-function level. It is deliberately warning-free itself — the three
  warnings the `build` assertions count come from `src/Fixture.Warning/Calculator.cs` alone — and it
  carries one deliberately failing test, because `rerun_failed` refuses before it ever builds when
  nothing failed, which would have made its leg of the sweep unable to fail. The sweep now asserts
  no member answered `ERROR`, so a tool that never reaches a build can no longer be counted as proof.

### Changed

- **`ToolRobustnessE2ETests` no longer excludes tools by bare name.** The `ProcessSpawning`,
  `WorkspaceMutating` and `Destructive` arrays are replaced by `ToolCensus.RobustnessExcluded`, seven
  `ToolExemption` records each stating why that tool cannot be swept, under a ratchet.
- **`TokenBudgetE2ETests.EveryReadToolStaysWithinTheGlobalCap` is replaced**, not deleted, by
  `ToolCensusE2ETests.EveryProbedReadTool_StaysWithinItsTokenBudget`, which covers its four tools and
  every other read probe as well.
- **`IMPROVEMENTS.md`** — **I93** moves from open to shipped, and **I91** and **I92** are re-examined
  and stay **not taken**, now with the measurement rather than the estimate: the declared-tag design
  for I92 was costed at ~14 call sites and an emitter census found **~30** across 15 `TerseSharp.Core`
  files, two of them load-bearing for behaviour (`XamlRename` filters on `Confidence is "EXACT"`, and
  `TextSearchService` strips its own `"  HEURISTIC  "` to build the `unique=` dedup key), for a
  0.89 % saving behind a MAJOR format change. `CLAUDE.md`'s census table records the gates that now
  enforce its three previously-unenforced rows.
- **`workspace_status` no longer runs the Razor source generators on projects that have no Razor**
  (I67). It walked **every** project calling `GetSourceGeneratedDocumentsAsync`, which forces a full
  compilation, to answer one `generator=ok|unavailable` word — measured at **1448 MB / 29 391 ms**
  against 415 MB / 2.2 s without it on a 148-project solution. A project that holds no
  `.razor`/`.cshtml` additional document cannot have produced Razor output, so it is skipped.

  This row had six falsified hypotheses behind it, and the seventh attempt only landed because the
  real cause was finally instrumented rather than guessed. It was never a product coupling.
  `MSBuildWorkspace` attaches a lazy `FileTextLoader` per document and the load never asks for a
  compilation, so **no `.cs` content is read at load time**. Unfiltered, the generator scan forced a
  compilation of every project on the first `workspace_status`, which materialized every document's
  text *before* the test appended to one. Filtered, nothing did — so when the watcher's edit was
  drained, `WorkspaceSync.ReplaceAsync` compared the document's *lazily read* text against the file
  and found them equal, because both sides read the same post-append bytes. No `ChangeKind.Code` bump
  followed, while `search_symbols` still saw the new type. The test now runs a search **before** the
  append, which parses every document and pins its text, so the edit must arrive through the watcher.

## [0.22.0] - 2026-08-06

**The improvements backlog is empty of fixable rows.** One row remains open —
**I67** — and it is now pinned to a single sentence with six falsified hypotheses and a named next
step, rather than a mystery. Everything else is either shipped or recorded in *Known limitations*
with the measurement that closed it.

### Added

- **`read_text` takes `maxChars`** (I94). `maxLines` cannot bound a file whose lines are very long —
  a 155-line range of this repo's own backlog file answered **50.5 KB** and was persisted to disk by
  the client instead of read. `maxChars` clamps to the same 128 000-character budget the reader
  already applied internally, and a clipped read still names the line to continue from. It bounds the
  file **text**; the gutter, the notes and the count line are not charged to it, and `headings=true`
  is not bounded by it — the description says both. When the budget runs out **inside** a line,
  the response says so explicitly (`line N was cut mid-way …`), because a line range cannot resume at
  a character offset and a bare `next: startLine=N` there would be a steer that never advances.

### Changed

- **`IndexE2ETests.ExternalCodeChange_LeavesTheXamlIndexIntact` polls for the generation it asserts**
  instead of relying on the incidental latency of the Razor generator scan. No assertion weakened;
  the test now fails deterministically rather than by timing, which is what the open **I67** row
  needs from it.

## [0.21.0] - 2026-08-06

**Backlog closure.** This release closes every open row in `IMPROVEMENTS.md` that had a fix — 24 of
them — plus three defects found while proving the fixes. Every one was a measured fallback, dead
call, unprovable answer or silent breakage from a real session.

**Response formats changed**, so an agent or script that parsed them must be updated: `build` reports
`warnings=N emitted`, a clipped `read_text` ends with `next: startLine=…`, `list_projects` prints each
project's path, a complete listing of 25+ records advertises its narrowing parameter, and
`workspace_status` can carry `mapped=`, `targetFramework=` and `idle=… compilations=dropped`. Under
this project's own rule that is a MAJOR change; on `0.x` the MINOR segment carries it, as `0.20.0`
did for the larger framing change.

**The tool surface goes from 83 to 86** — `changed_files`, `diff_symbols` and `diff_text`.

### Added

- **Three git tools — `changed_files`, `diff_symbols`, `diff_text`** (I73). Git was the largest
  fallback class measured in a week of real agent sessions: 575 `Bash` calls / 235 738 tokens, of
  which `git diff`/`git show` alone were 220 calls / 130 458 tokens. `changed_files` answers one line
  per file (`path  +added -deleted  status`, untracked included); **`diff_symbols` maps every hunk
  onto the declaration that contains it and answers with symbol ids** you feed straight to
  `get_symbol_source`, `EXACT` only when a hunk sits inside exactly one declaration and `HEURISTIC`
  with the raw line range and a reason otherwise; `diff_text` returns the bounded raw diff and is the
  last resort. All three take `baseRef=` and are scoped to the workspace root with git's own
  `--relative`, so a workspace nested inside a larger repository never reports a file outside it.
  **This is a second deliberate shell-out** — `GitRunner` over the shared `ChildProcess` runner that
  `DotnetRunner` now also uses, with the same deadline, drain and kill contract. The tool surface goes
  from 83 to **86**.
- **`build`, `run_tests`, `rerun_failed` and `list_tests` take `configuration` and `targetFramework`**
  (I69, I70), passed straight through as `dotnet -c` and `-f`. A Release-only failure and a single
  framework of a multi-targeted project are now reachable without a `Bash dotnet build -c Release`.
- **`read_text tail=N`** (I74) returns the last N lines the way `tail -n` does, so the end of a
  40 000-line log is addressable. Overrides `startLine`/`endLine`.
- **`search_text` and `search_regex` take `context=N` (0–5) and `unique=true`** (I74, I75). Context
  lines are indented continuation lines on the hit's own record, so a search no longer needs a
  follow-up `read_text`; `context=0` is byte-identical to the previous answer, asserted by a test.
  `unique=true` collapses repeated matching lines to the first record plus `x<count>`.
- **`search_text` and `search_regex` take `root=<absolute directory>`** (I74), so a log folder outside
  every workspace root is searchable — `read_text` already read outside roots; the searches did not.
  The answer carries an `outside-workspace` line naming the root. A relative root is refused, and a
  root that does not exist answers `DocumentNotFound` rather than a misleading zero.
- **`get_symbol_source` takes `symbolIds`** (I72, I80), returning several members in one response and
  reporting each id that does not resolve inline as `NOT_RESOLVED <id>` instead of failing the call.
- **Every `symbolId` tool takes `symbol` as an alias** (I77), and no tool declares `symbolId`
  required — a call with neither answers `ERROR InvalidArgument` naming `symbolId`, never the SDK's
  opaque `An error occurred invoking 'X'.`
- **`add_member` adds enum members**, addressed by the enum's symbol id, and **`replace_symbol` and
  `delete_symbol` work on an enum member** (I47). Adding an error code, a diagnostic id or an enum
  case no longer falls out of the compile-gated symbol path into `edit_text force=true`.
- **`add_member path=<file.cs>`** (I57) appends namespace-level type declarations to an existing
  file as one compile-gated edit, so a sibling type needs neither a whole-file `write_text` nor a
  forced text edit.
- **`write_text delete=true`** (I53) deletes a file. A `.cs` document goes through `EditGate`, so the
  removal is compile-gated and covered by `undo_last_change`; a path outside the root is refused.
- **`doctor` reports the machine's installed SDKs and runtimes** (I71) from `dotnet --list-sdks`,
  `--list-runtimes` and `--version`, so a missing .NET 6 runtime is named before a `run_tests` on a
  `net6.0` project fails in the test host. The old line is relabelled `server runtime` because
  `Environment.Version` describes the server process, not what the machine offers a build.
- **`workspace_status` reports `mapped=`** (I54) — how many analyzer or source-generator assemblies
  this process holds — so the I52 regression detector is observable without `unload_workspace`
  destroying the state being measured. Paths under `verbose=true`.
- **`SchemaCensusE2ETests`** (I93, I77): census gates discovered from `tools/list` asserting that
  every mutating tool takes `verbose`, every `symbolId` tool has a `symbol` sibling, and no tool
  declares `symbolId` required.
- **A workspace's Roslyn compilations are released once it goes idle** (I81, I82). One solution-wide
  `analyze` or `get_diagnostics` used to pin every project's compilation for the life of the process
  — measured at **5.8 GB still held 38 minutes after the last call, on a server using 0.00 s of CPU**.
  `LoadedWorkspace.DropCompilations` now re-forks the solution from `MSBuildWorkspace.CurrentSolution`,
  which discards the compilation cache, and refuses while any lease is outstanding. A timer sweeps
  after `--idle-minutes` (or `TERSE_IDLE_MINUTES`, default **15**, `0` restores the old behaviour),
  and **also** releases any workspace idle over a minute once the managed heap passes 2 GB, so the
  ceiling follows active work rather than the largest sweep the session ever ran. `workspace_status`
  prints `idle=<n>m compilations=dropped`, because a silent multi-second re-realization on a call the
  agent thought was cheap is exactly the confident-wrong-answer shape the response rules forbid.
- **`load_workspace` takes `targetFramework`** (I70), passed to MSBuild as the `TargetFramework`
  global property, so a multi-targeted solution no longer answers from whichever framework MSBuild
  happened to evaluate first. The framework is part of the load identity — loading the same solution
  under a different one replaces it — and `load_workspace` and `workspace_status` both print
  `targetFramework=` whenever one was chosen, so the answering framework is never implicit.

### Fixed

- **An applied `extract_interface` or `move_type_to_file` rewrote the user's `.csproj` and broke their
  next build** (I55). `MSBuildWorkspace.ApplyDocumentAdded` writes a redundant `<Compile Include="…" />`
  item plus a UTF-8 BOM, and repeating the refactor appended a duplicate until `dotnet build` failed
  `error NETSDK1022: Duplicate 'Compile' items were included` — so the tool answered `applied` and
  broke the build. Four earlier fixes were attempted and reverted; the prerequisite each of them
  lacked was a sound answer to "does this project glob this file", which now comes from MSBuild's
  **evaluated** properties (`ProjectGlobs`, on the newly referenced `Microsoft.Build` with
  `ExcludeAssets=runtime`) rather than a substring test on the one `.csproj` — correct for
  `Directory.Build.props`-hosted values, for `EnableDefaultItems=false`, and for the `<Sdk Name=…/>`
  element form, all of which the text-based guesses got wrong. The project file is snapshotted before
  the apply and restored through the new `AtomicWrite.BytesAsync`, but **only when the change is
  provably MSBuild's**: every added line must be an `<ItemGroup>` tag or a `<Compile>` item naming a
  file the edit just added, and nothing may be removed or modified — so a concurrent external edit is
  left alone rather than destroyed, which is what killed the second attempt. The discriminator
  requires `UsingMicrosoftNETSdk` before it trusts the two properties, because they are undefined in a
  legacy non-SDK project — where the `<Compile>` item is **required** and removing it would be
  strictly worse than the duplicate this fixes. All four project shapes are pinned by tests.
- **`undo_last_change` can revert a deleted document.** Reverting a `write_text delete=true` used to
  throw, because the restore replayed `WithDocumentText` for a `DocumentId` the solution no longer
  held; the snapshot was popped first, so the file stayed deleted and the undo was lost. The revert
  now re-adds a missing document, and it runs the same `.csproj` guard as any other added document.
- **Every child process the server spawned inherited the server's own stdin — the MCP protocol pipe**
  (I95). `DotnetRunner` redirected stdout and stderr but never stdin, so `dotnet build`, `dotnet test`
  and every `git` call was handed the live channel the client speaks on. Beyond the protocol hazard it
  was the dominant cost of a shell-out: measured against `fixtures/FixtureSolution`, the git E2E suite
  took **248 s (~50 s per call)** where the identical command from a shell in the same directory took
  **86 ms**; redirecting and closing stdin took the same suite to **5.9 s**. The fix lands in the one
  shared `ChildProcess` runner, so it applies to `build`, `run_tests`, `rerun_failed`, `list_tests`
  and the git tools alike.

### Changed

- **A clipped `read_text` names where to continue** (I76): `next: startLine=<first line not returned>
  (total=<lines>)`, plus an `outline: get_file_outline path=…` steer on a `.cs` file. A read the
  *caller's own* `startLine`/`endLine` ended is not clipped and gets no steer.
- **`list_projects` prints each project's workspace-relative path** (I49) and advertises `filter=`.
- **A complete listing advertises its narrowing parameter above 25 records** (I51), not only when it
  truncated — so `list_projects`, which has no cap, can finally say `filter=` exists.
- **`build` reports `warnings=N emitted`** (I58). MSBuild re-emits nothing for an up-to-date project,
  so the count is what *this* build produced, not a cleanliness verdict on the solution. Three
  routes to a positive "nothing recompiled" detector were refuted and none shipped; the wording no
  longer claims what it cannot prove.
- **The compile gate no longer rolls an edit back for a name the project never resolved** (I79). A
  `CS0246`/`CS0234` that the baseline already carried — or that lands in a file which did not exist
  before the edit — is reported as `PRE_EXISTING the project does not resolve a name this new file
  uses: …` with a remedy, and the edit is applied. Everything else keeps today's rollback, so a real
  regression is still refused. This removes the trigger for the most expensive habit measured in the
  session logs: a built-in `Write` to a `.cs` file after the gate refused a new test file whose
  package reference the workspace had never resolved.
- **The call-tool filter answers every binder failure structurally** (I77, I90), not only
  `ArgumentException`: an argument the SDK cannot coerce now returns `ERROR InvalidArgument` naming
  the tool's required and accepted parameters. `ToolBoundary` renders anything else as
  `ERROR Internal <Type>: <message>` with a remedy, under the new `TerseErrorCode.Internal`.

## [0.20.0] - 2026-08-06

**Response format changed, on every tool.** Measured over 1 050 real `terse` calls in one project's
session logs (2 127 134 response characters), roughly 19 % of every byte the server returned was
framing an agent cannot act on. This release removes it. `verbose=true` restores the previous shape
verbatim on every tool that takes the parameter, so nothing is lost — but an agent or script that
parsed a header line, `(truncated=…, total=…)` or the `(verbose=true …)` footer must be updated.
**A record's own text is never rewritten**: every compression here removes framing the server added,
never a character the payload owned.

### Changed

- **No response echoes the request.** The `<tool> <argument>` header line is gone from every tool;
  it is emitted only under `verbose=true`. Where the header carried something the caller could not
  derive — `get_symbol`'s resolved documentation id, `load_workspace`'s discovered solution path,
  `read_text`'s `outside-workspace` marker — that value moved into the body instead. Measured at
  2.70 % of all response bytes, 950 of 1 050 calls.
- **The summary line states the truncation only when there was one.** `4 usages in 2 files` instead
  of `4 usages in 2 files (truncated=false, total=4)`, and `1/17 matches truncated - narrow with
  glob= or maxResults=` when it was clipped. 87 % of the old counters reported a non-event.
- **`read_text` prints the `N: ` gutter only where the numbering jumps**, strips trailing whitespace,
  and drops blank lines in whitespace-insignificant files. A contiguous read now carries one line
  number. The gutter was 7.6 % of that tool's output, and `read_text` alone was 39 % of all bytes.
  The count line reports every line the range **covered**, so a dropped blank never makes a complete
  read report itself truncated. `verbose=true` numbers every line and keeps every blank.
- **`get_symbol_source` and `get_symbol` are dedented**, blank-line-free and trailing-space-free;
  `verbose=true` returns the member verbatim. A payload holding a `"""` or `@"` literal keeps its
  blank lines and trailing spaces, because there they are values rather than layout.
- **Outlines drop the parameter list from a member's short id** unless the type overloads that name,
  so `get_file_outline` prints `OrderService.Submit` and keeps `Reconciler.Reconcile(Order, decimal)`.
  Both still round-trip into every tool that takes a `symbolId`.
- **`search_symbols` and `find_implementations` no longer repeat the symbol name** in the description
  when the documentation id beside it already ends with it: `T:App.IExecutor  interface` rather than
  `T:App.IExecutor  interface IExecutor`.
- **`edit_text` and `write_text` report the file name alone** on a successful write —
  `OrderService.cs  changedLines=3` — because the caller supplied the path. Other edit tools keep the
  workspace-relative path, which they derived.
- **The `(verbose=true for the diff)` / `(verbose=true for the full report)` / `verbose=true lists
  them` footers are gone** from every response. The tool descriptions already say it.
- **The compile gate's counters are omitted when there is nothing to report.** `errors=N (+D)` and
  `warnings=N (+D)` print only when the count or the delta is non-zero; a `dryRun` always prints both,
  because there the counters are the answer.
- **`workspace_status` and `load_workspace` keep their telemetry behind `verbose=true`** — `loadMs=`,
  `elapsedMs=`, `lastUsedUtc=`, the `watch=`/`gen=`/`pending=`/`lastSyncMs=`/`gaps=` line and the
  `index=` hit/miss line. The sync line still prints unprompted when the watcher is off or degraded or
  a gap was seen, and the Razor generator line still prints unprompted when the generator is
  unavailable.
- **`format verify=true` / `cleanup verify=true` answer a clean scope with `clean`** and nothing else.
- **`build` renders its diagnostics workspace-relative**, so a failed build no longer repeats the
  absolute repository path on every line.
- **`TerseError` renders on two lines**: `ERROR <Code>: <message>` then `remedy: <remedy>`. A
  `SymbolNotFound` remedy lists at most 5 nearest ids, where the longest observed was 679 characters.

### Added

- `verbose` on `read_text`, `get_symbol_source` and `get_symbol`.
- `TextCompressor` and `ResponseCompression` in `TerseSharp.Core`, with unit coverage of the summary,
  header and payload-preservation contracts, plus `TokenBudgetE2ETests` assertions for `read_text`,
  `get_symbol_source`, `edit_text` and `workspace_status` against the widest fixture case.
- A `SplitHandler` partial type in `fixtures/FixtureSolution`, so the outline's short-id rule is
  proven against a name overloaded across two files rather than within one declaration.

## [0.19.0] - 2026-08-05

**Response format changed.** `load_workspace` and `workspace_status` no longer list the MSBuild load
failure messages; they report one line per failed project and keep the messages behind `verbose=true`.
The generation counter and index lines both gained a field. An agent that parsed `FAILED <message>`,
`gen=c…/rz…` or the `index=` line should re-read the two entries under **Changed**.

**Large solutions got faster and much lighter.** On a 148-project, 31 000-document solution:
`find_files` **2305 ms → 20 ms**, `search_text` **5547 ms → 685 ms**, and with
`--max-workspaces 1` the resident set after switching solutions is **3347 MB → 963 MB**.

### Added

- **`terse serve --max-workspaces N`, and `TERSE_MAX_WORKSPACES`.** The registry has always kept the
  four most recently used solutions loaded and unloaded the rest; nothing could change that number.
  A loaded workspace costs what Roslyn costs — measured at ~3 GB resident for a 148-project /
  31 325-document solution once its compilations exist — so four is a multi-gigabyte budget that a
  user working in one solution never asked for. The option takes precedence over the environment
  variable, an unusable value in either falls back to the shipped default of 4, and the default
  behaviour is unchanged.

### Changed

- **BREAKING (response format) — load failures are grouped per project.** `load_workspace` and
  `workspace_status` used to print one `FAILED <full MSBuild message>` line per diagnostic, up to
  twenty. On a solution whose NuGet audit is escalated to errors that is a wall of near-identical
  advisory text — measured at **6712 characters** of `workspace_status` on a 148-project solution,
  most of it the same `SharpZipLib` advisory repeated. The default response is now a
  `20 load failure(s) in 9 project(s); verbose=true lists the messages` header followed by one
  `FAILED <project>.csproj  messages=N` line per project, capped at twenty projects with a note when
  more were folded. Same response, **1211 characters**. `verbose=true` restores every message
  verbatim, exactly as before, and the `failures=` / `warnings=` counters are unchanged.
- **`workspace_status` reports a sixth generation counter and a fifth index.** The freshness line is
  now `gen=c12/p1/x3/r0/rz2/f4` — `f` counts file-tree changes — and the index line carries
  `paths(hit=7 miss=1 files=31324)`.

### Fixed

- **An unloaded workspace kept its compilations alive.** `RazorGeneratedMap` caches generated-document
  descriptions in a `static` dictionary keyed by `ProjectId`, and each entry holds an
  `INamedTypeSymbol` and a `Project` — both of which root the whole `Solution`, and therefore every
  compilation in it. Nothing cleared those entries, so `unload_workspace` and LRU eviction dropped the
  workspace without releasing its memory. A disposed workspace now forgets its own projects' entries.
- **Unloading a workspace now actually returns the memory.** Dropping the last reference is not the
  same as giving the pages back: with Server GC on a machine with free RAM there is no pressure to
  collect gen 2, so an evicted 3 GB solution stayed resident indefinitely. Measured on a 148-project
  solution, evicting it moved the working set by **57 MB**. `unload_workspace` and LRU eviction now
  end with a compacting gen 2 collection, which takes the same measurement from **3418 MB to
  652 MB**. It runs when a workspace is **actually** unloaded or evicted, never merely because a tool
  was called, and always after the gate that serialises loading has been released. On a capped server
  that means it can land inside a `load_workspace`, or inside the automatic reload a tool call
  triggers when the watcher saw the solution change — those are the calls that did the evicting. It
  costs about 1.3 s. The unload-and-retry that `build`, `run_tests`, `list_tests` and `clean` perform
  when a locked output blocks them passes `reclaim: false`, because it reloads the same workspace
  immediately; that recovery path is unchanged.

### Performance

- **`find_files`, `search_text` and `search_regex` no longer walk the directory tree on every call.**
  Each call used to enumerate every directory under the workspace root and allocate a `FileInfo` per
  file before it could match a single glob. They now answer from a path index that is built once and
  rebuilt only when the file watcher sees a file appear, disappear or get renamed — the same
  generation-keyed slot the XAML, resx, registration and Razor indexes use, so it is not trusted (and
  the walk happens anyway) when the watcher is off, degraded or behind. Measured on a 148-project /
  31 325-document / 45 941-file solution, warm median: `find_files **/*Service.cs`
  **2305 ms → 19.7 ms**, `search_text` **5547 ms → 685 ms**. The JetBrains Rider MCP answers the same
  two questions on the same solution in 30.5 ms and 386.5 ms.
- **`search_text` stopped decoding files that cannot match.** A literal search now scans the raw
  UTF-8 bytes of each file — vectorized, from a pooled buffer — and only decodes to a `string` when
  the needle is present or the file carries a UTF-16 byte-order mark. Previously every candidate file
  was decoded in full before the first comparison. `search_regex` still decodes every candidate: a
  regular expression has no single byte sequence to pre-scan for.
- **`search_text` and `search_regex` stopped renting a whole-file buffer for a file they are about
  to reject.** The binary probe now reads 4 KB into a small pooled buffer, and the full-size buffer
  is rented only once the file is known to be text. Previously every candidate — including a 8.7 MB
  workspace file or a 5 MB database segment — was rented at full size and released after the probe,
  and `ArrayPool<byte>.Shared` does not pool above 1 MB, so each of those was a fresh large-object
  allocation per file per search. Measured on a 148-project solution: eight identical `search_text`
  calls grew the working set by **491 MB before, 293 MB after**.
- **`search_text` and `search_regex` stopped reading binary files in full.** The 4096-byte NUL probe
  used to run on the decoded text, so a file was read and decoded before it could be rejected. It now
  runs on the first 4 KB of **bytes** and the rest is never read. On the solution above that is
  **2523 MB → 226 MB** of file content per search: 528 MB of `.ldb`, 338 MB of `.db-wal` and 192 MB
  of `.ctr201` were being read and thrown away on every call, none of which any extension allowlist
  named. A UTF-16 byte-order mark suppresses the probe, so wide text is not mistaken for binary.

## [0.18.0] - 2026-08-04

**Response formats changed.** `build`, `run_tests`, `rerun_failed` and `list_tests` no longer return
warnings unless `verbose=true` asks for them: a successful build is one line however many warnings it
produced, a failed one lists error-severity diagnostics only, and the output tail these tools fall
back to is now keyed on "no error was found" rather than "no diagnostic was found". An agent that
parsed `build ok  0 diagnostics`, `FAILED with no parsable diagnostics`, or a failed build's warning
lines should re-read the two entries below.

### Changed

- **BREAKING (response format) — `build` never returns warnings unless they are asked for.** A build
  that **succeeds** now answers in one line however many warnings it produced:
  `build ok  errors=0 warnings=37  elapsedMs=4235  (verbose=true for the full report)`. Previously a
  single warning tipped the response into the full report, so a solution with hundreds of warnings
  cost thousands of tokens on every green build. A build that **fails** now lists its
  **error-severity diagnostics only** and reports the rest as one
  `warnings=37 hidden (verbose=true for the full report)` note, instead of listing every warning
  beside the errors. `verbose=true` restores the previous report, every severity included.
  The quiet line's counters changed from `0 diagnostics` to `errors=0 warnings=N`, so a client
  matching on the old text must be updated. The failed build's summary line counts what was
  **parsed**, not what was printed — `1 diagnostics (truncated=true, total=3)` — so the response
  never claims the hidden warnings do not exist. Two guarantees are unchanged: a failure with no
  error-severity line still lists what it does have rather than answering with nothing, and a locked
  output file, a timeout and an unparsable failure are never condensed to the one-line form — a
  locked build still hides its warnings behind `verbose=true` like any other failure. **`warnings=N`
  counts what *this* build emitted**, so a repeat build that recompiled nothing reports `warnings=0`
  for a solution that has warnings; touch a source file, or read the count as "warnings from work
  this build actually did".
- **BREAKING (response format) — `run_tests`, `rerun_failed` and `list_tests` no longer return build
  warnings either.** When the build inside `dotnet test` fails, the run produces no results and the
  response used to end with the last 15 lines of raw output — which on a warning-heavy solution was
  fifteen lines of MSBuild warnings and none of the errors. That block is now the same shape as
  `build`: **error-severity diagnostics only**, plus one `warnings=N hidden` note, with
  `verbose=true` restoring every severity on `run_tests` and `rerun_failed`. Unlike `build`, these
  three have **no** "list the warnings when there is no error" fallback: a failure that carries only
  warnings answers with the raw output tail, bounded at 15 lines. That tail is now appended whenever
  no **error-severity** diagnostic was found rather than when no diagnostic at all was found, on
  `build` as well, so a failure whose only signal is a warning no longer loses the MSBuild or
  test-host message underneath it — and `verbose=true` stays a strict superset. Its header changed
  accordingly, from `FAILED with no parsable diagnostics; last output lines:` to
  `FAILED with no error-severity diagnostic; last output lines:`. The
  `no test results were produced` note no longer ends in `; last output lines:` because what follows
  it is now usually the errors. `list_tests` is unchanged on success — a listing that matched no
  name still answers in two lines.

## [0.17.1] - 2026-08-03

### Fixed

- **A loaded workspace no longer locks the analyzer and source-generator assemblies a solution builds
  from source.** Every `AnalyzerFileReference` is bound to a shadow-copying `IAnalyzerAssemblyLoader`:
  the directory containing the analyzer is copied once to a user-private
  `terse-analyzers/<content hash>/` cache and Roslyn maps the copy, so the file in the project's
  `bin/` is never mapped and the user's own
  `dotnet build` succeeds while the workspace is loaded. Previously any semantic call — a single
  `get_symbol` was enough — mapped the assembly in place for the lifetime of the server process, so an
  external build failed `MSB3027`, TerseSharp's own `build` and `run_tests` failed the same way, and
  `unload_workspace` could not release it. Measured on `fixtures/GeneratorSolution`: with the analyzer
  mapped in place and its source touched, `dotnet build` exits 1; with the shadow copy it exits 0 and
  the assembly stays writable through `get_symbol`, `analyze`, an edit and `undo_last_change`.
  Roslyn's own non-locking loader could not be reused — `IAnalyzerAssemblyLoaderProvider`,
  `AbstractAnalyzerAssemblyLoaderProvider` and `AnalyzerAssemblyLoader.CreateNonLockingLoader` are all
  internal in Roslyn 5.6 — and a collectible `AssemblyLoadContext` was refuted in 0.15.0 because MEF
  fixer discovery stopped resolving across the context boundary, so the copies load into the default
  context and fixer discovery is unchanged. The cache lives under the user-private local application
  data directory (never a world-writable `/tmp`) and is created `0700` on Unix, copies are published
  atomically through a staging directory and are content-addressed, dependency probing matches the
  requested assembly name and version rather than the first file with the right name, and orphaned
  copies older than seven days are swept at server start. If the copy cannot be made — read-only or
  full disk — the loader falls back to the original path, i.e. to the previous behaviour, rather than
  losing the analyzer. Two properties are unchanged from before and worth knowing: an analyzer
  **rebuilt while the server runs is still served from the copy loaded first** (the default
  `AssemblyLoadContext` cannot replace an assembly identity in place — restart the server), and the
  loader does synchronous file I/O because `IAnalyzerAssemblyLoader` is a synchronous interface with
  no async overload. `I52`.

### Changed

- **`unload_workspace`'s mapped-analyzer `WARNING` is now a regression detector, not the norm.** The
  block naming every analyzer or source-generator assembly still mapped into the server process
  remains, but with the shadow-copying loader above it no longer fires for a solution that builds its
  own analyzer, and the tool description no longer tells the agent to expect it. If it does fire, only
  restarting the server releases those files and the response still prints the pid.

### Added

- **`build`, `run_tests`, `list_tests` and `clean` accept a project *name* for `project=`.** The name
  `list_projects` prints is now addressable: it is matched against the solution's project files first
  and, failing that, against `*.csproj`/`*.vbproj`/`*.fsproj` under the workspace root, so a test
  project that is not in the solution still resolves. A path still wins when it exists, an unknown
  name answers `ERROR ProjectNotFound` naming the closest projects, and a name shared by two projects
  answers `ERROR AmbiguousProject` listing both instead of guessing. Previously a name was resolved as
  a path, handed to MSBuild and came back as `MSBUILD : error MSB1009: Project file does not exist` —
  an error with no remedy, from a tool the agent could not tell it had misused.
- **`list_projects` takes `filter=`**, keeping only projects whose name contains it. On a 145-project
  solution the unfiltered listing is ~7 000 characters, and the parameter was previously accepted by
  the caller and silently dropped.
- **`find_files` accepts `pattern=` as an alias for `glob=`**, matching `search_text` and
  `search_regex`, and `glob=` is no longer a required parameter — omitting both answers
  `ERROR InvalidArgument` with a remedy instead of the SDK's opaque message.
- **`unload_workspace` accepts `workspace=` as an alias for `path=`**, the name every other workspace
  tool uses. Its description now says it takes the solution path, not a worktree name.

### Changed

- **`clean` answers `ERROR ProjectNotFound` where it answered `ERROR DocumentNotFound`** for a
  `project=` that names no project or directory, because all four project-taking tools now resolve
  through the same path. The remedy is strictly more useful — it names the closest projects — and the
  behaviour is unchanged: the call is still refused rather than cleaning the whole workspace.

### Fixed

- **An unbound argument no longer escapes the error contract.** A missing or misspelled parameter was
  answered by the MCP SDK as `An error occurred invoking '<tool>'.` — no code, no remedy, nothing an
  agent could act on. A call-tool filter now renders it as `ERROR InvalidArgument`, naming the missing
  and the unrecognized parameters and listing the tool's required and accepted ones. Closes `I38`.
- **`run_tests`, `rerun_failed` and `list_tests` detect and recover from a locked output file** exactly
  as `build` and `clean` already did: the response carries `WARNING a locked output file blocked the operation`,
  and when a single workspace is loaded the server unloads it, retries the run and reloads. Before,
  `dotnet test` blocked by `MSB3021`/`MSB3027` returned its raw tail with no warning and no retry —
  the reason a session fell back to `Bash dotnet test` and then fought the lock by hand.
- **The still-locked note names the real cause and the process to restart.** A source generator
  referenced as `OutputItemType="Analyzer"` is loaded into the server's default `AssemblyLoadContext`
  and stays mapped for the process lifetime, so `unload_workspace` cannot release it and the user's own
  `dotnet build` keeps failing `MSB3027`. The note now says that, and prints this server's process id.
  The underlying lock is **not** fixed — tracked as `I52` in `IMPROVEMENTS.md`.
- **`ToolRobustnessE2ETests` no longer fabricates the `remedy:` line it asserts.** Its `CallAsync`
  caught the SDK's exception and synthesized `ERROR InvalidArgument … remedy: fix the arguments`, so
  the census could not fail on the very defect above; it now asserts the server's own payload and
  bans the opaque message outright.

## [0.17.0] - 2026-08-01

**Response formats changed.** `search_symbols` now reports the real `total=` and sets `truncated=true`
when it caps; `load_workspace` and `workspace_status` gained `failures=`/`warnings=` counters and stopped
listing MSBuild warnings as `FAILED`; `find_usages`, `explore_symbol`, `impact_of` and `resx_usages` tag a
usage in generated code `gen` instead of `src`; `read_text headings=true` prints an anchor slug column;
`xaml_styles` caps at 100; and `search_regex` anchors `^`/`$` per line. Every change makes an answer that
was wrong or unprovable correct — an agent that parsed the old shape should re-read the entries below.

### Fixed

- **`search_symbols` no longer claims a truncated answer is complete.** It capped the list at
  `maxResults` and then reported that number as the total, so every capped search printed
  `truncated=false, total=<cap>`. Measured on a 148-project solution: `search_symbols("OrderService")`
  answered `50 symbols (truncated=false, total=50)` where the real count is 178 — an agent reading that
  line stops, and silently misses 128 declarations. The summary now carries the real total, sets
  `truncated=true` and steers with `- narrow with kind= or maxResults=`. When the raw match set exceeds
  the internal dedupe ceiling the total is a count of declarations rather than of distinct symbols, and
  the response says so instead of implying an exact figure.
- **`find_files`, `search_text` and `search_regex` walked directories the rest of the server excludes.**
  They carried their own exclusion list (`.git`, `bin`, `obj`, `node_modules`, `.vs`, `.idea`) while
  `WorkspaceFiles` — used by every XAML, resx and Razor index — also excludes `.claude`, `artifacts`
  and `TestResults` and refuses to follow directory symlinks. On a repo with agent worktrees under
  `.claude/worktrees`, `find_files **/*.xaml` reported `total=1376` where the workspace holds 689, and
  `search_regex` returned two-thirds of its matches from stale copies of the same files. Both walkers
  now share one list and one symlink guard.
- **A usage inside generated code is tagged `gen`, not `src`.** `find_usages`, `explore_symbol`,
  `impact_of` and `resx_usages` labelled a hit in `obj/**/*.g.cs` as `src`, inviting an edit to a file
  the build regenerates.
- **MSBuild warnings are no longer reported as load failures.** `load_workspace` and `workspace_status`
  rendered every `WorkspaceFailed` diagnostic as `FAILED` and counted it in `failures=`, so a solution
  whose projects all loaded reported `failures=20` — NuGet advisories (NU1903) and target-framework
  notes (NU1701). They are now split: `failures=` counts diagnostics that actually stopped a project
  loading, `warnings=` counts the rest, and the warnings are listed only with `verbose=true`. That
  removes 20 lines from every `workspace_status` on a large solution. Load diagnostics are also
  collected through a concurrent queue, since MSBuild raises them from parallel project loads.
- **`razor_validate` no longer claims framework services are unregistered.** `RZR009` compared each
  `@inject` against `Add*` calls found in source, so `NavigationManager`, `HttpClient`, `IJSRuntime`,
  `IStringLocalizer` and friends — registered by the Blazor host, not by user code — were reported
  `NOT_REGISTERED  … InvalidOperationException at first render`. Measured on a real Blazor app: 466
  findings, of which the first ten were all false. Host-provided services are now excluded, and when
  the index meets `Add*` calls whose registered types it cannot read (`AddMudServices()` and other
  package extension methods) the finding says the service may be registered inside one of them instead
  of asserting a runtime failure. The suppression list is deliberately narrow — only services the host
  always registers. `IMemoryCache`, `IDistributedCache`, `IStringLocalizer`, `IHttpClientFactory`,
  `HttpClient` and `AuthenticationStateProvider` need an explicit `Add*` call, so they are still
  reported; suppressing them would have hidden the exact bug the rule exists to catch. The `Add*` calls
  counted as unreadable are only those that pass no type and no `typeof` — a collection `.Add(item)`
  or `.AddRange(items)` is not one, so the number in the message is a count of real registration
  helpers.
- **`razor_validate scope=solution` no longer rebuilds its DI index once per file.** The registration
  scan walked every document in the solution for each Razor file examined; it is now computed once per
  run, still lazily, so a 126-component app does one scan instead of 126.
- **`xaml_validate includeUnused=true` reads asynchronously and honours the workspace exclusions.** Its
  C# literal scan used a synchronous `Directory.EnumerateFiles(root, "*.cs", AllDirectories)` plus
  `File.ReadAllText`, walking `bin`, `obj`, `.claude` and `node_modules` and following symlinks.
- **`xaml_styles` caps its answer.** It had no `maxResults` and no truncation: `xaml_styles("TextBlock")`
  on a real WPF app returned 218 records in one response. It now takes `maxResults` (default 100) and
  reports `truncated=`.
- **The symbol writers keep the edited file's line endings.** `replace_symbol`, `replace_symbol_body`,
  `add_member`, `delete_symbol` and the refactors emitted CRLF into an LF file, leaving mixed endings;
  every edit now adopts the ending of the document it changes, and a new file takes it from a sibling
  **non-generated** source document rather than from the solution file. Adoption converts only `\r\n`
  and `\n` — never the other characters `String.ReplaceLineEndings` treats as breaks (`\f`, `\v`,
  U+0085, U+2028, U+2029), which occur inside verbatim string literals — and it runs only on a file
  whose existing endings are already uniform, so a mixed-ending file is left alone instead of being
  rewritten end to end.
- **`resx_validate` proves a zero result.** It answered `0 findings` with nothing to say how much it
  looked at; it now notes the number of families checked and the rules applied.

### Added

- **`search_text` and `search_regex` accept `query`.** Every other search tool on the surface takes
  `query` (`search_symbols`, `xaml_find`, `razor_find`, `resx_find`, `find_registrations`); these two
  took `pattern`, and a call with the wrong name failed with the MCP SDK's opaque
  `An error occurred invoking 'search_text'.` and no `remedy:` line. `query` is now the documented
  parameter, `pattern` stays as an alias, and a call with neither returns a structured error naming
  `query`. Both descriptions now also state what `total=` actually counts — matching **lines**, at most
  one per line — and that a zero result proves absence only in the files the walker searched.
- **`analyze` takes a directory, a glob and `changed=true`**, matching `format` and `cleanup`. The
  mandatory per-file gate over a task's touched files was one call per file; it is now one. The
  dead-code scan is scoped by the same resolved document set as the compiler and analyzer diagnostics,
  so a glob reports the dead code inside it and `changed=true` does not report dead code from files the
  task never opened. `changed` is part of the `sinceLast` history key, so a scoped run is not diffed
  against — and does not overwrite — the whole-solution baseline.
- **`get_file_outline usings=true`** lists the file's own using directives, so a new member's header can
  be written without reading the source.
- **`read_text headings=true` prints each heading's GitHub anchor slug**, so an in-page link is copied
  rather than derived by hand. Repeated headings are numbered the way GitHub numbers them — the second
  `## Added` is `#added-1` — which is most of them in a changelog.
- **`read_text` accepts an absolute path outside every workspace root**, tagged `outside-workspace`, so
  comparing a file against another repo no longer needs a full `load_workspace`. Every writer still
  refuses to leave the workspace.
- **`add_member` and `replace_symbol` accept several declarations in one call**, applied as one
  compile-gated edit. A set of members that reference each other no longer has to be added in
  dependency order, and `replace_symbol` can split a member into overloads.
- **`replace_symbol_body` accepts a bare expression on an expression-bodied member**, instead of
  wrapping it in braces and failing the compile gate with `CS0161`.
- **`load_workspace` and `workspace_status` take `verbose`**, which lists the MSBuild load warnings.
- **`load_workspace discover=true`** lists every `.slnx`/`.sln`/`.slnf`/`.csproj` under a directory,
  shallowest first, and loads nothing. Pointing the server at an unfamiliar repository previously had
  no answer at all — auto-discovery only walks *up* from the working directory — so it took a `Glob`.

### Changed

- **`search_regex` anchors `^` and `$` to each line.** It compiled without `RegexOptions.Multiline`, so
  the anchors matched the whole file: `^### Added` answered `0 matches` on a file with fifteen such
  headings while `### Added` answered thirty-seven. A silently-empty search is read as proof of
  absence, which is what the tool now says it is.

### Documentation

- **`README.md` and `NUGET_README.md` rewritten around what the server buys you** — that TerseSharp is
  the bridge between an agent and a C# codebase, and that the payoff is tokens, money, wall-clock time
  and round trips rather than a tool count. New up front: a TL;DR, a "what it saves you" section
  (money/time/fewer-wrong-edits) and a round-trip comparison. The GitHub README gains three colourful
  **Mermaid** diagrams — the bridge architecture (agent → guard → TerseSharp → Roslyn → disk), the
  four-stage development loop with the tools of each stage, and a sequence diagram contrasting
  `Grep`-and-read with one `find_usages` call. Mermaid is GitHub-only, so `NUGET_README.md` stays pure
  Markdown.
- **The comparison table is extended from 10 rows to 26**, adding the capabilities the alternatives do
  not have: `undo_last_change`, CI-asserted response budgets, one-line success with `verbose=true`,
  short symbol references that round-trip, the `EXACT`/`HEURISTIC` tag, steering truncation, the XAML
  resource graph, Razor/Blazor component API and validation, `@code` edits through the C# tools, the
  `.resx`/`.resw` translation lint, DI/endpoint tools, project-package-solution editing, live disk
  sync, `--read-only`, and the shipped skill plus `PreToolUse` guard hook. It now also appears in
  `NUGET_README.md`, which had none.
- **Leaner prose.** The README drops *Status*, *Design principles* and *What it deliberately doesn't
  do*, and moves the guard matrix, the freshness contract and the update check into `<details>` blocks:
  **6.8% fewer words** (6,144 → 5,726) at the same line count, while gaining three diagrams and a FAQ.
  A new FAQ answers the recurring questions (no IDE/licence, which agents, will it edit behind your
  back, huge solutions, VB/F#, git-DB-debugging scope, how the savings are measured) for human, agent
  and search-engine readers. `NUGET_README.md` keeps its XAML/Razor section, now also covering the
  Blazor validation and markup-aware rename it did not describe.
- **Corrected claims that had gone stale.** Tool count **82 → 83** (README badge, NuGet summary line);
  the `run_tests` per-failure message cap **12 → 30 lines** (`DotnetRunner.MaxMessageLines`); the
  worktree error spelled `AMBIGUOUS_WORKSPACE` is `ERROR AmbiguousWorkspace`; the Razor rule set is
  `RZR000`–`RZR010`, not the six ids previously listed as complete; the compile gate and
  `undo_last_change` are stated as covering the C#/Razor/refactoring edits only, since the `.resx`,
  `.xaml` and project/package/solution writers are file writes; and the token-budget claim now names
  what is actually asserted (the savings table, 21 assertions) instead of "every number".

## [0.16.0] - 2026-08-01

Two changes, both about what a tool response costs and what it tells you: every mutating tool stops
echoing back a diff you already know, and the server tells you when a newer release exists.

> **Response-format change (MAJOR under this project's rules).** An agent that parsed the unified diff
> out of an edit's response must now pass `verbose=true`. Everything a caveat would have told you —
> diagnostics, rollbacks, stale-workspace notes, `NOT rewritten` lists — still prints in full.

### Added

- **A new GitHub release is announced to the agent, once, on a tool response.** The channel is the only
  one every MCP client hands to its model — one extra **last line** on a tool response:
  `UPDATE terse 0.15.2 -> 0.16.0 is available - run: dotnet tool update -g TerseSharp`. **Response-format
  change:** any tool routed through `ToolBoundary` may now carry that trailing line, at most **once per
  server process**; everything above it is the unchanged answer, and a run with nothing to announce adds
  nothing at all.
  The check itself is one `HEAD` request to `https://github.com/…/releases/latest`, whose 302 `Location`
  names the tag — an empty body, no API token and no rate limit, against `api.github.com`'s 60/hour. It
  runs on a background task started after the host, so it cannot touch the fixed 60 s `initialize`
  ceiling, and it is deadlined at 3 s with no retry. The outcome — including a *failed* outcome — is
  cached in `~/.terse/update` (`TERSE_HOME`-aware) for 24 hours, so a restarted server inside that window
  makes no network call, and a broken network is not re-probed once per session.
  `TERSE_UPDATE=0` disables the check, the state file and the asset refresh below; `TERSE_UPDATE_URL`
  repoints the endpoint at an enterprise mirror or a test stub.

- **`terse serve` refreshes the skill and the guard hook to match the running binary.** After
  `dotnet tool update -g TerseSharp`, the installed `SKILL.md` still taught the *old* tool surface and the
  `PreToolUse` matcher could be a version behind — a stale skill is worse than no skill, because the agent
  acts on the wrong contract. Startup now compares the installed skill with the embedded asset and
  rewrites it when they differ, and re-applies the `terse guard` entry when its shape changed. It only
  refreshes what was actually installed: an absent skill is never created, an absent hook is never added,
  and every other hook in `settings.json` is left untouched.

- **`doctor` reports two new lines.** `assets: skill=current|stale|absent guard=…` (with
  `run: terse install --skill --guard` as the remedy) and `update: terse <version> is current` /
  `terse <running> -> <latest> is available`. `doctor` forces a fresh check rather than reading the cache,
  because it is an explicit diagnostic.

### Changed

- **Every mutating tool answers a success in one line per changed file; the diff moves behind
  `verbose=true`.** **Response-format change**, and the largest per-call saving in the surface: an edit
  used to return the whole unified diff on a result the agent had already decided to make.
  `replace_symbol_body`, `replace_symbol`, `add_member`, `delete_symbol`, `rename_symbol`,
  `extract_interface`, `move_type_to_file`, `move_type_to_namespace`, `change_signature`, `write_text`,
  `edit_text`, `xaml_set_property`, `xaml_add_element`, `xaml_remove_element`, `razor_set_attribute`,
  `razor_add_element`, `razor_remove_element`, `razor_set_directive`, `resx_set`, `resx_remove`,
  `resx_rename`, `project_create`, `project_set_property`, `project_add_reference`,
  `project_remove_reference`, `package_add`, `package_remove`, `solution_add_project` and
  `solution_remove_project` now answer `<tool> applied` + `<path>  changedLines=N` (+ `errors=N (+D) warnings=N (+D)`
  where the compile gate ran), and take `verbose=true` for the previous output.
  The short form is only emitted when there is nothing else to say: **`dryRun` is never condensed** —
  there the diff is the answer — and **every caveat still prints in full**: the `errors=/warnings=`
  deltas, a rollback, a new compile error, `0 files changed`, `compileGate=unavailable`,
  `workspace=stale`, `UNFIXED`, `designerStale`, and the `NOT rewritten` list a XAML-aware rename
  leaves. `rename_symbol` on a **Razor component** keeps the whole diff, because that result always
  carries a staleness caveat. Paths in the condensed line are workspace-relative, like every other
  path in a response.

- **`load_workspace`, `list_workspaces` and `unload_workspace` route through `ToolBoundary`.** They were
  the only three tools that bypassed it, so an expected exception surfaced as a raw MCP error instead of a
  rendered `ERROR … remedy:` line — and they could not carry the update notice. Their success output is
  unchanged.

## [0.15.2] - 2026-08-01

Seven defects found after 0.15.0 shipped — six by the review, one by CI on macOS.

> **0.15.1 is 0.15.0.** A `v0.15.1` tag was created on the 0.15.0 commit by mistake and the release
> pipeline published it before it could be stopped; deleting a pushed tag was not authorised. The
> package is byte-identical to 0.15.0 and contains **none** of the fixes below. Use 0.15.2.

### Fixed

- **`WorkspaceNotLoaded` on the first tool call after start.** The 0.15.0 fix for the cold-start
  handshake (**I28**) started the stdio transport *before* calling `Preload`, which is what assigns the
  `ready` task every tool awaits. That opened a window where a request arriving immediately found an
  empty registry and was answered `ERROR WorkspaceNotLoaded` instead of waiting. Reproduced by CI on
  macOS (`ReadOnlyServerE2ETests.ReadTools_StillWork`), which is the runner fast enough to hit it.
  `Preload` is assigned on the startup path again; the heavy work stays off it via the `Task.Run`
  introduced in 0.15.0, so the handshake is still not blocked by MSBuild registration or the first load.

- **`PathBoundary.SameFile` no longer calls `File.ResolveLinkTarget` on every comparison.** Because `||`
  short-circuits the other way, the symlink clause added in 0.15.0 ran a filesystem syscall on **both**
  operands for every pair that did *not* match — the common case in every scan over documents. Measured
  at ~108 µs per non-matching call, **~270× slower** than 0.14.0 (8 ms → 2 164 ms over 20 000
  comparisons), on `DocumentLookup`, `CodeFixService` (per diagnostic × per file × up to 25 passes) and
  `RazorContext`. Worse, it did not do what it was added for: a symlinked worktree is a *directory*
  link, so `File.ResolveLinkTarget` on the solution file returns `null`. Link resolution now lives in
  `WorkspaceRegistry` identity only, resolves the **parent directory** with `Directory.ResolveLinkTarget`,
  and runs once per `load_workspace` rather than once per comparison.
- **A `.razor` edit invalidates the generated-symbol cache again.** 0.15.0 replaced
  `RazorIndex.Invalidate` with `Sync.Noticed` and deleted the method — which was `RazorGeneratedMap.Forget`'s
  only caller. Since that map self-invalidates only on a *count* change, editing a component's content
  left `razor_usages`, `razor_codebehind` and `rename_symbol` resolving members from the pre-edit
  compilation, tagged `EXACT`, for the life of the process. `Noticed` now forgets the map on a Razor bump.
- **`project_*`, `package_*` and `solution_*` no longer force a solution reload for a `dryRun`.** The
  0.15.0 write-guard notified on any `IsOk`, and a `dryRun` returns `IsOk`; `ChangeKind.Project`
  unconditionally requests a rebuild, so previewing a diff cost a full MSBuild reload on the next call.
- **`solution_add_project` and `solution_remove_project` notify the solution file they actually wrote**,
  not the `.csproj` argument — which for `project_create` may not even exist yet.
- **`cleanup ids=` is case-insensitive again.** The 0.15.0 analyzer filter compared ids ordinally while
  the result filter used `OrdinalIgnoreCase`, so `cleanup fix=all ids=ca1822` selected no analyzer,
  produced no diagnostics and reported a clean pass having fixed nothing — a silent wrong answer.
- **The XAML `Mentions` pre-filter and the binding finder share one predicate.** The filter only looked
  at values *starting* with `{` while `XamlBindingService` matches a binding anywhere in the value, so
  `Text=" {Binding Amount}"` could make `rename_symbol` skip the file and report success.
- `GeneratedCode.InOutputDirectory` tests the final path segment again, matching pre-0.15.0 behaviour for
  a path that ends in `obj` or `bin`.

## [0.15.0] - 2026-08-01

Closes every remaining row in the improvements backlog.

### Changed

- **The watcher now covers Razor.** `ChangeKind.Razor` joins Code, Project, Xaml and Resx, and
  `WorkspaceGenerations` gains a fifth counter, so `workspace_status` prints
  `gen=c12/p1/x3/r0/rz2`. `.razor` and `.cshtml` were classified as `null` before, which meant no
  watcher coverage at all and no generation to key an index on. **Status-line format change.**
- `find_registrations` follows one level of `Add*` extension methods. A registration wrapped in
  `services.AddTrading()` is now reported at the call site as `AddSingleton<…>  via AddTrading()`, not
  only inside the helper. The helper's own body is still reported, and the chain is followed exactly
  one level - following it arbitrarily is whole-program analysis.
- `xaml_resolve` on a key that matches no keyed resource now lists the implicit styles whose
  `TargetType` is that key, tagged `HEURISTIC`, and **explicitly declines to name a winner** because
  the index does not model per-dialect resource lookup order. A wrong winner would be the confident
  wrong answer the response contract forbids.

### Fixed

- **`replace_symbol_body` accepts the expression body its own error message advertises.** `=> 42;`
  was wrapped as `{=> 42;}`, which parsed into an error-node block, passed the `is BlockSyntax` check
  and produced broken code that only the compile gate caught. Expression bodies are now applied as
  `ArrowExpressionClause`, and a block that fails to parse is refused instead of applied.
- **`RazorIndex` is per-workspace and generation-keyed.** It was a process-wide `static
  ConcurrentDictionary` with no bound, plus a full directory walk and one `stat` per file on every
  call at five sites - including `workspace_status`, which paid it on every status call. It now lives
  in `WorkspaceIndexes` beside the XAML and resx indexes, reuses unchanged documents from the previous
  generation, and is reported in the `index=` line. Closes **I21**.
- **`resx_files` and `resx_validate` no longer re-parse the overflow beyond the 128-document LRU.**
  The per-file translatable key set is cached on the index itself, which is replaced wholesale when
  the resx generation changes, so it is bounded without being unbounded. Closes **I22**.
- **The XAML sweep in `find_usages`, `rename_symbol` and `explore_symbol` no longer parses every XAML
  file.** Each `XamlFileRecord` now carries the identifiers its handlers, binding paths and `x:Class`
  mention, so only files that could match are parsed. Closes the half of **I25** those three tools
  pay; `xaml_find` and `xaml_validate includeUnused=true` still need whole documents by nature.
- **`cleanup fix=…` drives the analyzers with the requested id set.** `ids=` narrowed only the filter,
  so the whole analyzer set ran once per diagnostic id, up to 25 times per project. Analyzers are now
  filtered to those whose `SupportedDiagnostics` intersect the request. Closes **I14**.
- `unload_workspace` clears the fixer catalog, so an unloaded workspace stops pinning analyzer
  assemblies. Closes the practical half of **I15**; the collectible load context remains the only way
  to release the files themselves, and is now the sole content of that row.
- `project_set_property`, `package_add`, `package_remove` and `solution_add_project` tell the workspace
  which file they wrote, so they are correct under `--no-watch`. Closes **I19**.
- `PathBoundary.SameFile` resolves symlinks with `File.ResolveLinkTarget`, so a symlinked worktree no
  longer produces two registry entries for one solution. Closes **I20**.
- **The server answers `initialize` before it touches the workspace.** The preload ran on the startup
  path ahead of `host.RunAsync`, so MSBuild registration and the first solution load could eat into the
  fixed 60 s handshake ceiling - the cold-runner timeout seen on the v0.14.0 tag. The host starts
  serving first and the preload runs on the thread pool. Closes **I28**.
- An interleaved `edit_text` and symbol edit on the same file is covered by a regression test that
  asserts **both** changes survive. Closes **I10**, whose silent-revert form the watcher had already
  fixed; the failure that remained was the expression-body bug above.
- The E2E fixture retries the MCP handshake once when it times out, so a cold runner is a retry rather
  than a false red. This is belt-and-braces beside the `initialize` fix above.


## [0.14.0] - 2026-08-01

### Changed

- **`format`, `cleanup` and `clean` report one line per changed file instead of a diff.** `format` and
  `cleanup` print `path  changedLines=N` per file plus the `errors=/warnings=` counters; `clean` prints
  its counters and stops. `verbose=true` restores the diff and the per-directory list. A rolled-back
  edit, a locked directory and every `dryRun` keep the full output, because those are results that have
  something to say. Response-format change to three tools. Closes **I26**.
- **`write_text force=true` on a `.cs` file that is already a workspace document is now compile-gated.**
  It runs through `EditGate` exactly like `replace_symbol`: the diff, the `errors=N (+D)` counters, and
  a rollback if the write introduces a compile error. `allowErrors=true` opts out for a deliberate
  mid-refactor write. This closes the last hole in the compile gate the server advertises — the index
  task did 9 unchecked whole-file rewrites and the previous release did 6. A file that is not yet a
  document is still written directly; there is nothing to compare it against. Closes **I24**.

### Added

- **`format(changed: true)` and `cleanup(changed: true)`** limit the pass to files modified since the
  workspace loaded, so a post-edit sweep stops reformatting files the task never touched. Closes the
  half of **I23** that was still open; generated code under `obj/` was already excluded.
- **`xaml_add_element(position: "first" | "last")`.** `last` is the default and inserts before the
  closing tag; `first` inserts right after the opening tag. An element with no matching closing tag is
  refused rather than guessed at.

### Fixed

- **`replace_symbol` and `replace_symbol_body` no longer emit the replacement's opening brace at column
  0.** The new node is annotated and run through the Roslyn formatter, so a body passed with its own
  braces lands at the member's own indentation. Observed 20+ times in the previous task, each costing a
  `format` sweep afterwards. Closes **I27**.
- **`replace_symbol` no longer reports `applied` for a no-op.** A declaration whose full text matches
  what is already there answers
  `0 files changed - the declaration is identical to what is already there, so nothing was written`
  instead of a success that wrote nothing. Closes **I9**.
- **`replace_symbol` and `delete_symbol` work on fields.** A field symbol's declaring syntax is the
  variable declarator, so replacing it threw `InvalidCastException: FieldDeclarationSyntax →
  VariableDeclaratorSyntax` and deleting it left a dangling `private int ;`. The target is now promoted
  to its field declaration, and a field that shares one declaration with others (`int a, b;`) is refused
  with a remedy naming what to do. Closes **I8**.
- **`get_file_outline` on a file of top-level statements no longer answers `0 types`** — a claim it
  cannot support, which reads as "the file is empty". It now reports the statement count, the file's
  length and `use read_text`, with a line range per statement. Closes **I18**.
- **`SymbolNotFound`'s `nearest:` line no longer suggests a candidate the resolver would also reject.**
  A name that cannot round-trip — a constructor, an operator, a generic method, a member of a generic
  type — is offered as its documentation id instead of the short form. Closes **I16**.
- **A rebuilt analyzer at an unchanged path no longer serves stale `CodeFixProvider` instances.**
  `FixerCatalog`'s key now includes each analyzer reference's last-write time and length, and the
  process-wide cache is bounded at 32 entries. Closes the correctness half of **I15**; the collectible
  load context it also asks for is still open.
- `xaml_set_property`, `xaml_add_element` and `xaml_remove_element` tell the workspace which file they
  wrote instead of relying on the watcher, so they are correct under `--no-watch` too. Partly closes
  **I19**; `project_*`, `package_*` and `solution_*` still rely on the watcher.
- `load_workspace` matches an already-loaded solution by file identity rather than by normalised path
  string, so two spellings of the same solution no longer produce two entries that make every later
  call ambiguous. Closes the practical half of **I20**.
- CI: `dotnet format style --verify-no-changes` failed on `IDE0022` after 0.13.0. The rule is now part
  of the pre-push check (`cleanup verify=true fix=style` and `fix=analyzers`, plus `format verify=true`).

## [0.13.0] - 2026-08-01

### Changed

- **A green `run_tests` and a clean `build` now answer in one line.** Measured over this repo's own
  sessions, a passing suite cost 60-150 tokens of counters, warnings and timing blocks that no agent
  ever acts on. `run_tests` on a run where `exitCode=0`, nothing timed out, `total > 0` and there are
  no failures returns
  `run_tests PASSED  passed=478 skipped=0 total=478 durationMs=122371  (verbose=true for the full report)`;
  `build` with `exitCode=0`, zero diagnostics and no locked output returns
  `build ok  0 diagnostics  elapsedMs=4235  (verbose=true for the full report)`. **Any failure, any
  diagnostic, a timeout, a zero-test run and a locked output all keep the full report** - the short
  form is only ever emitted for a result that has nothing else to say. `verbose=true` restores the old
  response, and `includePassed` or `slowest` on `run_tests` imply it. `rerun_failed` takes `verbose`
  too. This is a **response-format change** to `build`, `run_tests` and `rerun_failed`.
- `run_tests` prints up to 30 lines of a failure message, was 12, so a multi-line assertion diff
  survives.
- `AmbiguousWorkspace` and `WorkspaceNotFound` now list each workspace as
  `App.slnx (worktree) -> C:\full\path` instead of the path alone, so the remedy names something that
  actually resolves.

### Added

- **`read_text(path, headings: true)`** returns a markdown file's heading map with line ranges and no
  body, and **`read_text(path, section: "## Commands")`** returns one section. Locating two sections of
  a 216-line `CLAUDE.md` used to mean pulling the whole file (~2.6k tokens); the heading map is ~40
  lines. Closes **I1**.
- **`edit_text(path, section: "## Commands", newText: ...)`** replaces a whole markdown section with no
  `oldText` at all, which removes the read-then-match round trip on every documentation edit. Closes
  **I2**. `oldText` is now optional; passing neither `oldText` nor `section` is refused.
- `write_text` creates the directories its target needs instead of failing with
  `DirectoryNotFoundException`. Closes **I3**.

### Fixed

- **`edit_text` no longer fails on a line-ending mismatch.** Matching falls back to a
  line-ending-normalized comparison and maps the result back to the file's real offsets, so an `\n`
  `oldText` matches a CRLF file and only the replaced region is rewritten. Measured on this repo's own
  session log, **130 of 577 `edit_text` calls (22.5%) failed with `oldText matched 0 times`**, and the
  remedy - "include more surrounding text" - made the next attempt *less* likely to match. When
  nothing matches, the error now names the file's closest lines
  (`L21: public static async Task<Result<string>> ...`) instead. Closes **I7**.
- `write_text` keeps the line endings of the file it overwrites, and uses the solution file's dominant
  ending for a new file, so the next `format` no longer rewrites the whole document. Closes **I12**.
- **`add_member` no longer glues the new member to the previous one or to the type's closing brace.**
  It inserts a blank line before the member and keeps `}` on its own line. In two prior tasks this
  defect cost **9 `add_member` calls -> 12 corrective `edit_text` calls** and **6 -> 8** - every one of
  them a `force=true` line edit on C#, the exact fallback the server exists to remove. Closes **I11**.
- **`workspace=` resolution no longer answers `AmbiguousWorkspace` for a hint that names exactly one
  workspace.** Hints are ranked - full path, solution file name, solution name without extension,
  worktree name, root directory name, then substring - and only ties *within the best tier* are
  ambiguous. Loading a repo and a solution nested inside it (this repo and its `fixtures/`) now
  resolves a path hint to the **innermost** workspace containing it rather than refusing. 88
  `AmbiguousWorkspace` errors appear in this repo's own session log. Closes **I5** and **I13**.
- `read_text` no longer counts a phantom trailing line: a file ending in a newline reported
  `total=N+1`.

### Performance

- **Every file-system call on the request path is asynchronous.** `read_text`, `write_text`,
  `edit_text`, `search_text`, `search_regex`, every `.resx`, XAML and Razor writer, the project and
  solution file writers and `terse install` now use `File.ReadAllTextAsync`/`WriteAllTextAsync` and
  `FileStream` with `FileOptions.Asynchronous`; `AtomicWrite.Text` became `AtomicWrite.TextAsync`.
- **`search_text` and `search_regex` scan files in parallel and allocate nothing per non-matching
  line.** They used to materialize one `string` per line of every file and call `string.Contains` on
  each. They now read each file once and walk it with a vectorized `MemoryExtensions.IndexOf` over the
  span (`Regex.EnumerateMatches` for `search_regex`), materializing a string only for a line that
  matched, and fan out over `Parallel.ForEachAsync`. File sizes come from the directory enumeration
  rather than a `FileInfo` stat per candidate.
- `edit_text` counts occurrences with a span scan instead of allocating a full copy of the file with
  every occurrence removed.
- `FileGlob` matches against a `stackalloc` buffer instead of allocating a separator-normalized copy of
  every path it tests, and skips the copy entirely for a path that has no backslash.

## [0.12.0] - 2026-08-01

### Fixed

- **A file created or edited outside the symbol tools is now part of the workspace.** A loaded
  solution was a snapshot taken at load time and nothing ever re-read it, so `write_text` on a new
  `.cs` followed by `replace_symbol` returned `SymbolNotFound`, and an external edit — your IDE,
  `git checkout`, `dotnet format` — was answered from the load-time snapshot **with an `EXACT` tag**,
  which is the response contract's worst failure: a confident wrong answer the agent cannot detect.
  Each workspace now runs a `FileSystemWatcher`, but the watcher is only a hint: state changes after a
  **content comparison**, so a dropped, duplicated or out-of-order OS event can delay a refresh and
  never corrupt one, and the server's own writes are naturally no-ops. Sync is **lazy** — events
  accumulate and are drained by the next call that needs semantics, so a `git checkout` storm costs
  one reload rather than one per file. Before answering about a specific file, its
  `(LastWriteTimeUtc, Length)` is compared against the last known stamp, which catches an event the OS
  dropped and is why `--no-watch` is still correct. A changed `.csproj`, `.props`, `.targets`, `.sln`,
  `global.json` or `.editorconfig`, a `.cs` added or removed under a project's directory, a watcher
  buffer overflow and an over-cap pending set all reload the solution rather than guess; a call
  already holding a lease keeps answering from the snapshot it was addressed against.

- **`undo_last_change` actually reverts now.** It stored whole `Solution` snapshots and replayed them
  through `TryApplyChanges`, which refuses a solution whose workspace version has moved on — so every
  undo after a real edit answered `the workspace refused the revert`. No test had ever exercised a
  successful undo, only the empty-history path. Undo now replays the previous **document texts** onto
  the current solution.

- **A workspace lease is released when a tool call fails.** The sync point held a lease across an
  `await` with no `try`/`finally`, so a cancelled call or an `IOException` from a file being written
  leaked it: the lease count never returned to zero, the `MSBuildWorkspace` was never disposed, and
  `unload_workspace` reported success while MSBuild kept its file locks — defeating the documented
  unload → build → load recipe.

- **The resx document cache was `static`, unbounded and shared by every workspace in the process.**
  Keyed by absolute path and pruned only by an edit, it grew monotonically for the life of the server
  and outlived the workspace that filled it. It is now a per-workspace bounded cache that dies with
  its workspace, so a long-lived server holding several worktrees cannot accumulate parsed resources
  it will never read again.

- **An edit made through TerseSharp's own tools now moves the generation counters.** The counters only
  ever moved for a change the watcher *found on disk*, and an edit applied through `add_member`,
  `replace_symbol`, `rename_symbol` or `undo_last_change` leaves the in-memory solution and the file
  byte-identical, so the drain saw nothing to report. That was invisible while nothing depended on the
  counters; with an index keyed on them it would have meant `find_registrations` answering *"no
  AddSingleton/AddScoped/AddTransient call mentions this type"* for a registration the same session had
  just written — a confident wrong answer with no staleness marker. Applying a solution change now
  bumps `Code`, and `xaml_set_property`/`xaml_add_element`/`xaml_remove_element` and the `resx_*`
  writers bump `Xaml` and `Resx`, so a tool's own write invalidates the indexes that read it instead of
  waiting on watcher latency.

### Added

- **`load_workspace(reload: true)`** discards the in-memory solution and reads it from disk again.
  Generation counters carry over across the reload and the undo history is cleared, because those
  snapshots belong to a workspace that no longer exists. Concurrent callers that all notice the same
  staleness cost **one** reload, not one each.

- **Per-kind generation counters on `workspace_status`** — `Code`, `Project`, `Xaml` and `Resx`, not
  one shared number, so a `.cs` edit does not invalidate a XAML graph and a `.resx` edit invalidates
  nothing Roslyn holds. `workspace_status` grows exactly one line:
  `watch=active gen=c12/p1/x3/r0 pending=0 lastSyncMs=8 gaps=0`. A reload bumps `Code` and `Project`
  only, because it rebuilds the Roslyn solution and says nothing about markup or resources — so a
  `.csproj` save does not invalidate a XAML cache. The counters carry across a reload instead of
  restarting at zero; they answer "changed since I last looked", so a consumer compares them for
  inequality rather than ordering.

- **`--no-watch` and `TERSE_WATCH=0`** turn the watcher off for constrained containers where inotify
  limits make it unreliable; freshness then rests on the per-file stamp check. `terse doctor` reports
  whether this platform supports file watching at all.

- **Undo provenance.** An external change to a file an undo snapshot covers drops that snapshot and
  every snapshot above it, and `undo_last_change` says so — `nothing to undo - 2 snapshot(s) were
  dropped after an external change to src/Foo.cs` — rather than silently reverting someone else's
  work. A reload reports the whole stack as dropped for the same reason.

### Changed

- **The guard names a tool that can actually create a file.** `Write`/`Edit` on a `.cs` path that does
  not exist was denied with a remedy listing `replace_symbol_body`, `replace_symbol`, `add_member` and
  `rename_symbol` — **none of which creates a file**. An agent that needed a new type was left with a
  denial and no legal move, which is exactly how a 0.8.0 session ended up on `edit_text force=true`.
  The denial now names `write_text(path, content, force=true)` for a missing **rooted** path; for a
  relative path, which the hook process cannot resolve against the agent's working directory, it
  offers creation only as the "if it does not exist yet" case, so it never recommends overwriting a
  file that does exist. Every `.cs` **write** denial carries the clause that a file written that way
  is picked up automatically. `find`, `fd`, `ls`, `dir`, `tree`, `wc` and `nl` joined the shell
  text-read list, because `find . -name "*.cs"` walked straight past the guard that `find_files`
  replaces.

- **`write_text` and `edit_text` tell the workspace what they wrote**, and the six file and text tools
  opt out of the sync point: they answer from disk, so forcing a reload before a `read_text` would be
  pure cost.

- **XAML, resx and DI questions are answered from a per-workspace index instead of re-walking and
  re-parsing the whole tree on every call.** Thirteen call sites each did a full recursive scan:
  `xaml_resolve` re-parsed every `.xaml` in the solution to answer about **one** key, `xaml_validate`
  did it to check **one** file, `xaml_styles` to look up **one** type name, and `xaml_localization`
  paid **two** whole-tree walks — one for markup, one for resources — in a single call. The index is
  built once per (kind, generation) and reused until the watcher's per-kind counter moves, so a repeat
  question costs one interlocked read and **zero** file I/O; concurrent callers that all miss share a
  single build rather than one each. When a generation does move, only the files whose
  `(LastWriteTimeUtc, Length)` changed are re-parsed and the rest are carried over: on a 200-file tree
  a one-file edit costs **1 parse instead of 200**. When the watcher is `Off` or `Degraded` the index
  verifies by stamp sweep before answering, which is why `--no-watch` still sees an external change on
  the next call. Any doubt — a watcher gap, an over-cap pending set, a reload in flight — rebuilds from
  scratch rather than guessing. Per-file *records* (keys, names, styles, `x:Uid`s, resource references)
  are always cached; parsed documents live behind a bounded LRU (128 documents or 32 MB of estimated
  document bytes, whichever binds first) because an `XDocument` costs 5-10× its file and caching 1 500
  of them would be a 150-300 MB regression. No tool's response format changed.

- **`workspace_status` reports the index counters** — one more line,
  `index=xaml(hit=12 miss=1 files=9) resx(hit=4 miss=1 families=2) code(hit=0 miss=0 calls=-) documents=9/128 parses=9` —
  so the hit rate is provable from a status call rather than paid for on every response.

- **The guard names the XAML query tools before `find_files`, and sees PowerShell.** `Glob` or a shell
  walk over a `.xaml`/`.axaml`/`.paml` pattern now names `xaml_find`, `xaml_resolve` and `xaml_styles`
  first, because globbing XAML is nearly always a search for a key, a name or a style rather than a
  question about which files exist; the `.resx` remedies name `resx_find` and `resx_validate` beside
  `resx_files`. `Get-ChildItem`, `gci`, `Get-Content`, `gc`, `Select-String` and `sls` joined the shell
  text-read list — on Windows the fallback is PowerShell, and it walked straight past the guard.

## [0.11.0] - 2026-08-01

### Added

- **Ten `razor_*` tools — Razor and Blazor answered through the compiler.** The Razor compiler is a
  Roslyn source generator, so a loaded workspace already knows the type behind every `<Card />`;
  nothing surfaced it. `razor_outline` prints a `.razor`/`.cshtml` file's directives, its element tree
  with every component resolved to its type, and the members declared in `@code`, each at its
  **Razor** line. `razor_component` answers "how do I use this" from source **or** from a referenced
  package: every `[Parameter]` and `[CascadingParameter]` with its type, which are `[EditorRequired]`,
  and the routes it declares. `razor_find` searches components, elements, attributes, directives,
  expressions and routes. `razor_bindings(validate: true)` resolves every `@bind`, `@on*`, `@ref` and
  `asp-for` against the component's own type and reports `EXACT`, `NO_SETTER`, `UNRESOLVED` or
  `UNRESOLVED_CONTEXT`. `razor_codebehind` links the `.razor` to its `.razor.cs`, `.razor.css`,
  `.razor.js` and its `_Imports` chain.
- **`razor_validate` — the faults the compiler does not catch.** An attribute matching no
  `[Parameter]` compiles clean and throws `InvalidOperationException` at render; two components on one
  `@page` route throw `AmbiguousMatchException` at navigation; an `@inject` nothing registers throws at
  first render. `RZR001`–`RZR010` report those, plus a missing `[EditorRequired]`, a `@bind` with no
  setter, a route parameter with no property, a mistyped `@ref`, an orphan `.razor.css` and markup
  that will not parse — each naming the runtime failure it prevents.
- **`razor_set_attribute`, `razor_add_element`, `razor_remove_element`, `razor_set_directive` —
  compile-gated Razor edits.** An element is addressed by the path `razor_outline` prints or by
  `#ref`, formatting outside the edited span survives byte-for-byte, the result is re-parsed, and the
  **Razor generator re-runs** so an edit that introduces a compile error is rolled back with the error
  at its `.razor` line (~170 ms per regeneration). `dryRun` and `allowErrors` behave exactly as they do
  for C# edits.

- **The C# edit tools reach into `@code`.** `replace_symbol_body`, `replace_symbol`, `delete_symbol`
  and `add_member` now recognise a member whose declaration maps into a `.razor` file, edit the Razor
  source through that mapping, and go through the same regeneration gate. `add_member` on a component
  inserts into its `@code` block, creating one when the file has none.
- **`rename_symbol` renames a component properly.** A Blazor component's class name comes from its
  file name, so renaming the type alone is meaningless: the file, its `.razor.cs`, `.razor.css` and
  `.razor.js` siblings, the partial class inside the code-behind and every `<Card …>` / `</Card>` in
  markup are renamed together, all-or-nothing, with `dryRun` support.

### Fixed

- **Razor answers pointed into `obj/`.** `get_diagnostics` and `analyze` reported a `@code` error at
  `obj/…/Home_razor.g.cs:117` where `dotnet build` says `Home.razor:13`, and `find_usages` reported a
  component used in markup inside the generated file. Both now report the **mapped** location, and no
  response contains a generated `*_razor.g.cs` path — following one meant editing a file the next
  build overwrites. **Response-format change:** locations for Razor-backed symbols now carry the
  `.razor` path and line.
- **`search_symbols` was blind to Blazor components.** Roslyn's source-declaration search skips
  source-generated documents, so `search_symbols Card` returned nothing for a component declared in
  `Card.razor`; components are now listed at their `.razor` path.

### Changed

- **`list_endpoints` includes Razor routes.** Every `@page` template is reported with the component
  it sits in, beside the `Map*` registrations.

- **`workspace_status` reports Razor generator health** — `razor=<n> files generator=ok|unavailable`.
  When the Razor generator does not run (a target SDK newer than the server's Roslyn), Razor
  semantics are reported unavailable rather than silently empty, and `razor_validate` says so as
  `RZR000` instead of reporting component rules it cannot compute.

- **The guard covers Razor.** `.cshtml`, `.razor.css` and `.razor.js` are denied to `Read`/`Edit`
  alongside `.razor`, `Grep type=cshtml` is denied, and the denial names the `razor_*` tool to use
  instead. Plain `.css` and `.js` stay allowed — matching is by extension plus the `.razor.css` /
  `.razor.js` pair. **Behaviour change:** `.cshtml` was previously documented and tested as allowed.

- **The guard intercepts `dotnet build` and `dotnet test`.** It only ever denied reads and edits, so

## [0.10.0] - 2026-08-01

### Added

- **`clean` — the `dotnet clean` equivalent, surface 72 → 73.** It deletes the `bin` and `obj` directories of the workspace or of one project and answers with `projects=`, `files=` and `freedBytes=` instead of MSBuild output. Unlike `dotnet clean` it also removes `obj`, which is the case that actually unsticks a stale build, and when the loaded workspace's own MSBuild file locks block the delete it unloads, retries and reloads - the recovery `build` already had, now shared. It refuses any path outside the workspace root, only ever deletes a directory literally named `bin` or `obj`, honours `--read-only`, and `dryRun=true` lists what would go. It is **not** covered by `undo_last_change`, because that history holds Roslyn solutions, not files.

- **`cleanup` applies code fixes: `fix=usings|style|analyzers|all`.** `fix=usings` is the default and is byte-for-byte what `cleanup` did before. `style` applies every `IDE*` code fix, `analyzers` every non-`IDE` one (CA and third-party), `all` both - the in-process equivalent of `dotnet format style` and `dotnet format analyzers`. Fixers come from the project's own analyzer references plus the bundled Roslyn feature assemblies; `ids=` and `severity=` narrow the pass with the same vocabulary as `analyze`, so `analyze` names an id and `cleanup ids=<that id>` fixes it. Every fix goes through the compile gate and is rolled back if it introduces an error, and a diagnostic that no fixer covers - or whose fixer throws or offers nothing - is reported as `UNFIXED <id> x<count> - <reason>` rather than silently skipped.

- **`verify=true` on `format` and `cleanup`.** Replaces `dotnet format --verify-no-changes`: no write, no diff, one verdict line - `clean`, or `VERIFY_FAILED n file(s) would change` followed by the paths. The green case is the common case and now costs a line instead of a diff.

### Changed

- **`format` and `cleanup` take a glob or a directory in `path=`.** A file path still resolves to one document; a path containing `*` or `?` is matched against every document's workspace-relative path, and an existing directory takes everything under it. `path=null` still means the whole solution and an empty `path=""` is still refused with `DocumentNotFound`.

- **`format` and `cleanup` never rewrite generated code.** A whole-solution, glob or directory pass now skips anything under `obj`/`bin` and anything named `*.g.cs`, `*.generated.cs`, `*.Designer.cs`, `AssemblyInfo.cs` or `AssemblyAttributes.cs`. An explicitly named file is still honoured. Rewriting `obj/…GlobalUsings.g.cs` was a real, silent side effect of every whole-solution cleanup.

- **The guard intercepts `dotnet format` and `dotnet clean` as well.** They were allowed because nothing replaced them; `format`, `cleanup fix=…`, `cleanup verify=true` and `clean` now do, so both are denied wherever they appear in a compound command, naming the replacement. `dotnet restore`, `pack`, `publish`, `run` and `tool` stay allowed.

- **`TerseSharp.Core` references `Microsoft.CodeAnalysis.CSharp.Features`.** The SDK ships the IDE code-style analyzers with fixer assemblies that fail to load against the Roslyn version this server runs on (`TypeLoadException` on first use), so the fixers now come from the matching Roslyn feature package instead. This grows the packaged tool.


## [0.9.0] - 2026-08-01

### Added

- **Eight `.resx`/`.resw` localization tools** — the surface goes from 64 to 72. `resx_files` lists every
  resource family with its cultures, entry counts, missing-translation total and designer file;
  `resx_get` prints each key with its value per culture and `MISSING` where a translation is absent
  (`values=false` lists keys only, at a fraction of the cost of reading the file); `resx_find` searches
  key, value or comment across every family; `resx_usages` reports the generated designer property
  resolved through Roslyn as `EXACT` plus `GetString`, localizer indexers, `x:Uid`, `[Display]` and Razor
  literals as `HEURISTIC`, with `composedLookups=N` so "no usages" is never claimed as proof when the
  solution builds keys at runtime; `resx_set` adds or updates one key or a batch of `Key=Value` lines and
  creates a missing culture file from the neutral header; `resx_remove` deletes a key from one culture or
  the whole family and refuses while it is still referenced unless `force=true`; `resx_rename` renames
  across the family and rewrites the references it can prove, all or nothing; `resx_validate` reports
  `RESX001` missing translation, `RESX002` placeholder mismatch (separating the missing-`{n}` case from
  the extra-`{n}` case that makes `string.Format` throw), `RESX003` unused (opt-in, `HEURISTIC`),
  `RESX004` duplicate name, `RESX005` orphan, `RESX006` empty value, `RESX007` whitespace trimmed for
  want of `xml:space`, `RESX008` unsorted and `RESX009` stale designer.
- Every write is **surgical**: only the addressed `<data>` element is rewritten, so the schema header,
  `resheader` rows, entry order, indentation, line endings and byte order mark survive, and a result that
  would not parse is refused before anything is written. Typed and binary entries are reported
  `TYPED`/`BINARY` and passed through untouched. A multi-file edit that fails part way restores the files
  it already wrote.

### Changed

- **`terse guard` covers `.resx` and `.resw`.** A denied read, glob, grep or edit on a resource file now
  names `resx_get`, `resx_find` and `resx_set` instead of the C# tools.
- **`AtomicWrite` preserves the byte order mark of the file it replaces.** Every write went out as UTF-8
  without a BOM, so editing a Visual Studio-written `.resx` or `.xaml` showed a whole-file encoding change
  in git. It now detects the existing preamble and writes the same one; a new file is still BOM-free.
- **`xaml_localization` shares the resource index** instead of carrying its own `.resx` reader, so the two
  cannot drift; its `resourceFiles=` count is unchanged in meaning.
- `SKILL.md` teaches the eight tools, the `RESX00n` rules, and that `resx_*` and `xaml_*` writes are file
  writes and therefore outside `undo_last_change`.
- **The guard also intercepts `dotnet build` and `dotnet test`.** It only ever denied reads and edits, so
- **The guard intercepts `dotnet build` and `dotnet test`.** It only ever denied reads and edits, so
  the two shell-outs the server most obviously replaces — `build` and `run_tests` — went straight
  through, and the README even documented `dotnet build App.csproj` as an intentional allow. Now
  `dotnet build`, `dotnet test`, `dotnet msbuild`, `dotnet vstest` and bare `msbuild` are denied
  wherever they appear in a compound command, naming the tool that replaces them. `dotnet`
  `restore`, `pack`, `publish`, `run` and `tool` stay allowed: **no TerseSharp tool replaces
  them**, and a denial that cannot name an alternative is a wall rather than a redirect. The shell
  text-read check is also evaluated per command segment now rather than against the whole string.

- **The README and NuGet page document `terse install --guard`.** It shipped in 0.8.0 but the
  enforcement section still described the hook as something you write yourself; both files now give
  the command, a worked example of a denial, and the exact matrix of what the guard denies, what it
  allows (`.css`, `.csv`, `.cshtml`, `.csx` — matching is by file extension, not substring) and why a
  malformed payload allows rather than blocks. Every row was verified against the shipped binary.

## [0.8.0] - 2026-08-01

### Added

- **`explore_symbol` and `impact_of` — one call where three were needed.** Orienting on a symbol meant
  `get_symbol` + `find_usages` + `find_implementations` and assembling the answer by hand;
  `explore_symbol` returns the signature, the XML doc, the location, the usage count split into `src`
  and `test`, the implementation count, the XAML sites and the files it is used in. `impact_of` adds
  the projects that would recompile, so a rename's blast radius is one call instead of three plus
  reasoning.
- **`find_registrations` and `list_endpoints` — the .NET questions grep structurally cannot answer.**
  `AddScoped(typeof(IRepository<>), …)`, a factory delegate or an `AddMyFeature()` extension means the
  concrete type never appears beside the interface, so a text search finds nothing and the agent
  concludes the service is unregistered. `find_registrations` scans the loaded solution's syntax for
  every container call and, when nothing matches, **says that assembly scanning or a container module
  may be responsible** rather than implying the type is unregistered. `list_endpoints` does the same
  for every `Map*` call.
- **`terse guard` and `terse install --guard`.** Every token the server saves on a call the agent never
  makes is zero, and an agent with TerseSharp installed still reaches for `Read`/`Grep` out of habit.
  `terse install --guard` writes a Claude Code `PreToolUse` hook; `terse guard` is the hook itself —
  it reads the payload on stdin and **denies** a built-in on a `.cs`, `.csproj`, `.xaml` or `.axaml`
  path, naming the tool to use instead. It covers the shell too: `grep`, `cat`, `sed` and friends do
  not escape by running in `Bash`. Malformed input allows rather than blocks, so a hook failure can
  never wedge a session.
- **`xaml_styles`** reports every `Style`, `ControlTemplate` and `DataTemplate` that targets an element
  type — keyed and implicit — with the `BasedOn` chain resolved, so "why does this control look like
  that" stops meaning "read `Generic.xaml` and every theme dictionary".
- **`xaml_localization`** joins every `x:Uid` in the workspace to the `.resx`/`.resw` entries that name
  it. A uid with no entry is reported `UNRESOLVED` rather than omitted, so an untranslated element is
  visible instead of silently absent.
- **`xaml_add_element` and `xaml_remove_element`** complete the structured XAML edit surface, addressed
  the same way as `xaml_set_property` and refusing anything that would not parse. Adding to a
  self-closing element is refused with the reason rather than producing invalid markup.
- **`xaml_validate includeUnused=true`** reports `x:Key` and `x:Name` declarations that no XAML
  attribute and no C# string literal references. It is opt-in and tagged `HEURISTIC`, because
  reflection and `FindResource` can reach a declaration no static scan sees.
- **`analyze sinceLast=true`** reports only the diagnostics that appeared since the previous `analyze`
  of the same scope, plus which ones were fixed, so a red→green loop pays for the delta rather than
  re-printing the unchanged set on every iteration.
- Test count: 267 unit and 330 E2E.

## [0.7.0] - 2026-07-31

> **This is a MAJOR change — several tools changed their response format.**
> `get_file_outline` and `get_type_outline` print short member references instead of documentation
> comment ids (`ids=full` restores them); `find_usages` gained a `src`/`test` column and an optional
> `in <Type>.<Member>` one; every mutation and `dryRun` carries `errors=N (+D) warnings=N (+D)`; a
> truncated listing appends `- narrow with <parameter>`; and the XAML tools print workspace-relative
> paths, carry a `dialect=` note, report `HEURISTIC` where `xaml_find` used to claim `EXACT`, and count
> the whole tree in `total` rather than only what they printed.

### Fixed

- **Dialect detection could not fire for Avalonia or MAUI.** `DetectDialect` matched substrings that do
  not occur in either framework's root namespace — `avaloniaui.net` (the documentation site, not the
  markup namespace `https://github.com/avaloniaui`) and `dotnet/maui` (the real one is
  `http://schemas.microsoft.com/dotnet/2021/maui`). Every Avalonia and MAUI file was reported as
  `dialect=wpf`, and so was every WinUI file that did not happen to declare a `Microsoft.UI.Xaml`
  prefix. Detection now matches the real namespaces, treats the UWP/WinUI `using:` prefix form as
  WinUI, and falls back to Avalonia for `.axaml`/`.paml`. No fixture existed for any dialect but WPF,
  which is why no test could fail; there is one per dialect now.
- **`xaml_validate` reported a resource as unresolved when it was declared in another file.**
  Resolution was file-local, so on any real application — where keys live in `App.xaml`,
  `Themes/Generic.xaml` or a chain of `MergedDictionaries` — `XAML003` fired on keys that resolve
  perfectly at runtime. A confident false error is worse than no check: it sends an agent hunting for
  a declaration that exists and invites it to "fix" working markup. `XAML003` now consults every XAML
  file under the workspace root and reports a key only when it is declared nowhere.
- **`xaml_bindings` printed the file name instead of the workspace-relative path**, so two views of
  the same name were indistinguishable. Every XAML record is workspace-relative now, like the rest of
  the surface.
- **`xaml_find` tagged a substring match on an element's type name `EXACT`.** `EXACT` means
  Roslyn-resolved; a text match is `HEURISTIC` and now says so.
- **`xaml_outline` counted elements it did not print.** With a `depth` cut the summary reported the
  whole tree as shown, so `truncated` read `false` on a truncated answer.
- **`xaml_find` aborted on one unreadable file or denied directory.** It walked with a single
  `EnumerateFiles`, the same defect fixed for `search_text` in 0.4.0. Enumeration is isolated per
  directory now, and `bin`, `obj`, `.git` and `node_modules` are pruned during the walk rather than
  filtered afterwards.

### Added

- **`xaml_resolve` — where a resource key actually comes from.** One call reports every declaration of
  an `x:Key` across the workspace with its file, line, type and scope (`local`, `app`, `theme`),
  ordered nearest-first, instead of the agent reading `App.xaml` and each merged dictionary in turn.
  A key declared nowhere says so explicitly rather than answering with an empty list.
- **`xaml_bindings validate=true` — binding paths checked against the real type.** The data context is
  resolved from `x:DataType` (Avalonia, MAUI, WinUI) or `d:DataContext="{d:DesignInstance …}"` (WPF),
  including inheritance from an ancestor element, the XAML prefix is mapped through its
  `clr-namespace:`/`using:` declaration, and each path segment is resolved against the Roslyn symbol —
  nested paths included. A missing member is reported with the nearest member name as a suggestion.
  WPF has no compile-time binding check at all, so this is the only static answer available there.
  When no data context is in scope, or the declared type is not in the solution, the record says
  `UNRESOLVED_CONTEXT` and stays `HEURISTIC` — it never reports an error it cannot prove.
- **`xaml_validate scope=solution`** checks every XAML file in one call and reports how many it read.
- **`xaml_outline filter=named|keyed`** lists only the elements that carry an `x:Name` or an `x:Key`,
  so a large `ResourceDictionary` does not have to be printed in full.
- **`x:Uid` is a first-class citizen.** `xaml_names` reports it alongside `x:Name`, and `xaml_find`
  takes `kind=uid` — the link between XAML and its localization keys was previously invisible.
- **The binding validator refuses to guess.** A path it cannot resolve member by member — `{Binding .}`,
  an indexer, a WPF current-item `/` path, an attached property in parentheses — is reported
  `UNSUPPORTED`, never `ERROR`. Interfaces are searched through `AllInterfaces`, so an interface-typed
  data context does not report every valid binding as missing. A prefixed type name whose `xmlns` does
  not resolve, or whose simple name is ambiguous across the solution, answers `UNRESOLVED_CONTEXT`
  rather than validating against a same-named type from an unrelated namespace.
- **A XAML file that cannot be parsed is never silently dropped.** It would otherwise remove its keys
  from the resource index and make every one of them look unresolved. `xaml_validate` and `xaml_resolve`
  report how many files were unreadable and switch unresolved-resource checking off while any are;
  `scope=solution` reports the unparseable file itself as `XAML000`.
- **The XAML walk does not follow directory junctions or symlinks**, which a self-referential link would
  otherwise turn into an unbounded traversal.
- **`find_usages` names the member each usage sits in, and whether it is production or test code.**
  A record was `path  EXACT  ref  12:5, 40:9` — enough to find the file, never enough to end the
  investigation, so the agent opened the file anyway. It is now
  `path  EXACT  ref  src  12:5, 40:9`, and with `containers=true`
  `path  EXACT  ref  src  in OrderRouter.Route  12:5, 40:9`. The containing declaration comes from the
  document's syntax tree, which is already parsed, so it costs no compilation; the `src`/`test` column
  comes from whether the owning project references a test framework. Naming the member splits the
  answer into one line per member rather than per file, which on a widely-used symbol measured 3× the
  tokens, so it is off by default. This is a response-format change.
- **Every edit reports the diagnostics it leaves behind.** `EditGate` already compiled the changed
  projects and their dependents to decide whether to roll back, then threw the numbers away. Each
  mutation — and each `dryRun` — now carries `errors=N (+D) warnings=N (+D)`, so an agent stops issuing
  a separate `analyze` after every edit, and `dryRun` becomes a real preview. The delta alone is not a
  rollback oracle — one error can disappear while another appears, leaving `(+0)` on an edit that would
  be refused — so a `dryRun` that would be rolled back also says `WARNING … would be rolled back` and
  names the errors it introduces. `allowErrors=true` still skips the analysis and reports no counts;
  it is also the way to get the old cheap diff-only preview back, since the gate now compiles the
  changed projects and their dependents on `dryRun` too.
- **A symbol can be addressed by name, not only by its documentation id.** `M:Trading.OrderService.Submit(Trading.Order)`
  is 60 characters an agent has to reproduce byte-exactly, and one typo cost a whole round trip. Every
  tool that takes a `symbolId` now also accepts `OrderService.Submit`, `Submit`, or
  `OrderService.Submit(Order)` when a parameter count disambiguates an overload. A name that matches
  one symbol resolves; a name that matches several returns `ERROR AmbiguousSymbol` listing their full
  ids — which is the disambiguation call the agent would have had to make anyway — and a name that
  matches nothing names the nearest symbols. Documentation ids keep working exactly as before.
  The qualifier may be as long as you like: `OrderService.Submit`, `Trading.OrderService.Submit` and
  `Fixture.Trading.OrderService.Submit` all resolve, so pasting back an id with the `M:` removed works.
  A name is never resolved by guessing: a qualifier only matches a containing **type** (or a namespace
  when the symbol is itself a type), a parameter list is counted at nesting depth zero so a generic
  argument's comma cannot select the wrong overload, the candidate list declares how many of the total
  it is showing, and a name matching more than 100 symbols is refused outright rather than resolved
  from a truncated search.
- **The token budget suite covers the widest symbol, not only the narrow one.** `find_usages` was
  asserted against a 4-usage fixture symbol, which a format change that tripled the cost on a
  46-usage symbol passed unchanged. There is now a budget on the widest symbol in the fixture and an
  assertion that the default answer costs less than the `containers=true` one.
- **Outlines name members the short way, and the name they print is a name every tool accepts.**
  `get_file_outline` and `get_type_outline` emitted a documentation comment id on every line —
  `M:TerseSharp.Core.ReferenceService.FindUsagesAsync(TerseSharp.Core.LoadedWorkspace,Microsoft.CodeAnalysis.ISymbol,System.Int32,System.Threading.CancellationToken)~System.Threading.Tasks.Task{System.String}`
  is 205 characters against 125 for the signature beside it, so roughly 60% of every member line was
  an id derivable from the rest of the line. They now print `ReferenceService.FindUsagesAsync(LoadedWorkspace, ISymbol, int, CancellationToken)`,
  which resolves back to the same symbol through the name resolution above. The short form is used
  **only where it round-trips**: a constructor, destructor, operator, indexer, explicit interface
  implementation, generic method or member of a generic type keeps its documentation id, because a
  name cannot address those — an E2E test feeds every reference each outline prints back into
  `get_symbol` and asserts none of them errors. `ids=full` prints documentation ids for everything,
  and any other value is refused rather than silently treated as `short`. The outline budget test
  tightened from two thirds of the file it replaces to half. This is a response-format change.
- **A truncated answer names the parameter that narrows it.** `truncated=true, total=412` told an
  agent it was missing results without saying what to do, so the usual next move was to re-run with a
  bigger `maxResults` and pay for the whole list. Every listing tool now appends
  `- narrow with <parameter>` when, and only when, it truncated: `glob=` for text search, `severity=`,
  `ids=` or `path=` for diagnostics, `depth=` or `filter=` for a XAML outline, `kind=` for XAML search.
- **`rename_symbol` rewrites the XAML that names the symbol, and `find_usages` shows it.** Renaming a
  code-behind handler left `Click="OnSubmit"` pointing at a method that no longer exists, and renaming
  a bound property left `{Binding Symbol}` bound to nothing — neither is a compile error in WPF, so the
  compile gate certified a broken UI as clean. Both now travel with the rename, and both appear in
  `find_usages` so the blast radius is visible first. The rewrite happens **only** where an `x:Class`
  or an `x:DataType`/`d:DataContext` proves the reference is to that member; a binding with no declared
  context is listed as `NOT rewritten` rather than rewritten on a guess.
- **`xaml_codebehind`** reports the `x:Class` a file binds to and every event handler it names, with
  the element and event each sits on, instead of reading the `.xaml.cs` to find out what the markup
  wires up.
- **`xaml_set_property`** sets or adds one attribute on one element, addressed by the element path
  `xaml_outline` prints, `#Name` or `key=Key`. It edits the tag in place so the file's formatting
  survives, returns a diff like every other mutation, honours `dryRun` and `--read-only`, and refuses
  an edit whose result would not parse rather than writing broken markup. This replaces line-based
  `Edit` on the file shape agents are measured worst at.
- Test count: 232 unit and 285 E2E.

## [0.6.0] - 2026-07-31

### Fixed

- **Central Package Management was inferred from a file name.** Any `Directory.Packages.props` on the
  way up made `package_add` write the version there and leave the reference version-less — even when
  the file sets `ManagePackageVersionsCentrally` to `false`, or does not set it at all, in which case
  NuGet is not managing versions centrally and a version-less `PackageReference` does not restore.
  The property must now say so, and only the nearest file is consulted, as MSBuild does. The property
  is an ordinary MSBuild property, so the project file and every `Directory.Build.props` up to the
  workspace root are consulted too; a value that is an unresolved MSBuild expression is treated as
  enabled, because writing a version into a CPM project fails the restore with NU1008.
- **`find_implementations` had no result cap.** Every other listing tool declares `truncated`/`total`
  and caps; this one returned every implementation of an interface, which on a wide abstraction is an
  unbounded response. It takes `maxResults` (default 100) like its siblings.
- **A single enormous line could blow the `read_text` response budget** by its own length, because the
  budget was charged after the line was appended. A line that would exceed the remaining budget is now
  truncated with a `(+N chars)` marker.
- **A multi-gigabyte file could exhaust memory during a text search.** `StreamReader.ReadLine`
  materialises one line at a time, which is no protection against a file with no newlines. Content
  search skips files over 16 MB and says how many it skipped; `find_files` still lists them.
- **`PositionFormat.Relative` returned an empty string** for a diagnostic with no file, where the rest
  of the codebase renders `-`.
- **Two more E2E suites leaked a server process each.** The fixture leak fixed in 0.4.0 was fixed only
  in the shared fixture; `CompileGateE2ETests` and `ReadOnlyServerE2ETests` each start their own
  server and still relied on disposing the client alone. All three now go through one
  `TerseServerProcess` helper that owns the process and kills the tree on teardown — including when
  the MCP handshake itself fails, which is the case that used to strand a server holding MSBuild
  locks on the fixtures.

### Changed

- **`undo_last_change` and `unload_workspace` answer with a header line** like every other tool,
  instead of a bare sentence. This is a response-format change; the text of the outcome is unchanged
  and still on its own line.

### Added

- **A positive-path matrix over the whole tool surface.** `ToolHappyPathE2ETests` calls every tool
  with valid arguments and asserts a non-`ERROR` response headed by the tool's own name. Until now the
  robustness sweep only proved that tools *fail* well — a server that answered `ERROR` to everything
  would have passed it. A completeness test forces every advertised tool to be either on the matrix or
  in a named exclusion list, so a new tool cannot arrive untested. Mutating tools run with
  `dryRun: true`. Each case asserts a record only that tool can produce, so a tool that resolves
  nothing and returns an empty body fails; a header alone is not a pass. The four process-spawning
  tools and four whose success path the fixture cannot express are listed explicitly, and a second
  test fails if that list names a tool the server no longer advertises.
- **A read-only sweep.** Every one of the 22 mutating tools is called against a `--read-only` server
  and must answer `ERROR ReadOnly`, so a new mutating tool that forgets its `RejectWrite()` gate is
  caught rather than silently writing.
- **Negative coverage for `build`, `run_tests` and `list_tests`**, which every sweep had excluded:
  a project outside the workspace, and `test` combined with `filter`.
- Test count: 167 unit and 237 E2E.

## [0.5.0] - 2026-07-31

### Fixed

- **`package_add` could write outside the workspace it was given.** With a blank `project` the path
  resolved to the workspace root itself, passed the containment check, and the Central Package
  Management lookup then walked *parent directories without any boundary* until it found a
  `Directory.Packages.props` — in a nested checkout that is the outer repository's file, which it
  edited. Found by the new robustness sweep, which corrupted this repository's own
  `Directory.Packages.props` on its first run. The lookup now stops at the workspace root, a blank
  package id or path is refused, and a sentinel test asserts no tool writes outside the workspace.
- **`solution_add_project` accepted anything.** A blank path added `<Project Path="." />` to the
  solution. A blank path is refused and the target must end in `.csproj`, `.fsproj` or `.vbproj`.
- **`package_list` reported success for a project that does not exist**, answering `0 references`
  instead of `ERROR DocumentNotFound` — an agent would conclude the project had no dependencies.
- **`package_list` and `project_properties` read project files outside the workspace.** Unlike every
  write tool they never went through the containment guard, so
  `package_list(project:"../../../elsewhere/App.csproj")` returned that file's references — and, once
  `package_list` learned to fail on a missing file, became a filesystem-existence probe. Both are
  contained now.
- **A parallel failure could escape as an untyped error.** `Parallel.ForEachAsync` surfaces
  `AggregateException`, which `ToolBoundary` did not recognise, so an expected inner failure would
  have been rethrown instead of rendered. Aggregates are unwrapped and rendered like any other.

### Changed

- **Every reported path is workspace-relative.** `find_usages`, `find_implementations`,
  `search_symbols`, `get_symbol`, `get_symbol_source`, `analyze`, `get_diagnostics` and the dead-code
  findings printed absolute paths, repeating the workspace root on every record. Paths outside the
  workspace are still printed in full. This is a response-format change.
- **`get_file_outline` and `get_type_outline` take `signatures` (default `true`).** With
  `signatures=false` the outline is ids, accessibility and line ranges only — measured on
  `EditGate.cs` at 50% of the raw file against 71% with signatures. The default is unchanged.
- **`build` recovers from its own file locks.** It now runs without holding the workspace lease, and
  when MSB3021/MSB3027 or "being used by another process" appears it unloads the workspace, retries
  the build, reloads, and says so. Symbol ids are unaffected; `undo_last_change` history is
  discarded, which the response states. When the retry is still blocked the response says that too,
  and names the real cause: a running process that owns the file — a server started from the output
  directory being rebuilt — which unloading a workspace cannot release.
  The retry only runs when exactly one workspace is loaded: unloading one of several would let an
  unhinted call silently resolve to the wrong checkout during the rebuild, which is the one failure
  `AmbiguousWorkspace` exists to prevent. A reload that fails is reported rather than swallowed.
- **The advertised tool schema is smaller.** Repeated parameter descriptions were trimmed:
  `tools/list` went from 7,488 to 7,121 tokens — a fixed cost paid on every session.

### Performance

- **The per-project loops run in parallel** in `analyze`, `get_diagnostics`, dead-code analysis,
  `search_symbols` and symbol-id resolution, bounded by processor count. Dead-code analysis also
  parallelises across candidate members, and its outer project loop is sequential so the two levels
  cannot multiply into `ProcessorCount²` concurrent solution-wide searches. Output is unchanged and
  deterministic: results are collected per project and flattened in project order — never in
  completion order — then grouped and sorted before rendering. Four stress tests assert byte-for-byte
  identical answers across repeated runs, verified on this repository's own solution as well as the
  fixture.

### Added

- **A robustness sweep over the whole advertised surface.** `ToolRobustnessE2ETests` reads
  `tools/list` from the running server and calls every tool with garbage arguments, with no
  arguments and with empty strings, asserting each answers a structured response with a `remedy:`
  line, never a stack trace, and that the server is still healthy afterwards. New tools are covered
  automatically. Alongside it, `ToolEdgeCaseE2ETests` (inverted ranges, ranges past EOF, negative
  line numbers, invalid and catastrophic regexes, malformed symbol ids, non-C# files, blank
  arguments, out-of-workspace paths) and `ToolStressE2ETests` (determinism under repetition,
  40 concurrent calls, oversized `maxResults`, a 20,000-character pattern).
- Test count: 144 unit and 159 E2E.

## [0.4.0] - 2026-07-31

### Fixed

- **`read_text` refused every file over 64 KB, including when a line range was asked for.** The size
  check ran before the range was applied, so a 194 KB file answered
  `'…' is 194048 bytes, over the 65536 byte cap` with the remedy `pass startLine and endLine to read
  a range` — advice the caller had already followed. An agent that hit this had no way forward inside
  the server and fell back to reading the file with a built-in tool, which is the one outcome this
  project exists to prevent. The cap is gone: `read_text` streams the file, returns the lines asked
  for, and truncates instead of refusing. It never materialises the whole file, so a multi-gigabyte
  file costs a scan rather than the memory.
- **`analyze` scoped to one file reported findings from other files, all of them generated.**
  `analyze path=src/…/FileGlob.cs` answered with five `CS8019` diagnostics, every one of them in
  `obj/Debug/net10.0/*.g.cs`, and none in the file that was asked about: the dead-code findings never
  received the path filter, and generated output was never excluded. The tool that the "check every
  file you touched" workflow depends on was returning pure noise. Dead-code findings now honour the
  path, and `obj/`, `bin/`, `*.g.cs`, `*.designer.cs`, `AssemblyInfo.cs` and `AssemblyAttributes.cs`
  are excluded from `analyze` and `get_diagnostics` alike — **except at `Error` severity**, where a
  generated file's diagnostic is a real build break and is always reported, and except when the
  generated file is the one named in `path`.
- **`get_file_outline` could not see enums or delegates.** The outline collected
  `TypeDeclarationSyntax` only, so a file declaring nothing but an enum answered `0 types` and an
  agent reasonably concluded the file was empty — then read it with a built-in tool. Enums, their
  members, and delegate declarations are now listed.
- **One unreadable file failed an entire search.** `search_text`, `search_regex` and `find_files`
  walked with a single `EnumerateFiles`, so an `IOException` on one locked file — or a denied
  directory — aborted the whole call. Directory and file enumeration, opening and reading are each
  isolated now; an unreadable entry is skipped and the search completes.
- **A workspace evicted while a call was using it was disposed under that call's feet.** LRU eviction
  and `unload_workspace` disposed the `MSBuildWorkspace` immediately, so an in-flight tool call could
  observe a cleared solution or an `ObjectDisposedException` that carried no error code and no remedy.
  `WorkspaceRegistry.Resolve` now hands out a `WorkspaceLease`; disposal waits for the last lease to
  be released. `ObjectDisposedException` and `OperationCanceledException` are also rendered as proper
  `ERROR` records rather than escaping as untyped failures.
- **The compile gate ignored the projects an edit could break.** `EditGate` compared error counts only
  in the projects holding the changed documents, so changing a public signature broke every dependent
  project while the edit was reported as applied. The gate now also compiles the projects that
  transitively depend on the changed ones.
- **The undo history could interleave.** `TryApply` recorded the previous solution outside the lock
  that guards the history, so two concurrent edits could record the wrong snapshot. Applying and
  recording are one critical section now.
- **The E2E suite left orphaned `terse serve` processes behind**, whose file locks then broke the next
  build. The fixture owns the server process itself and kills the process tree on teardown.

### Changed

- **`find_usages` groups its results per file.** A file with twelve usages was twelve lines, each
  repeating the full path; it is now one line — `path  EXACT  ref  12:5, 40:9, 77:3` — with a separate
  line per distinct confidence and reference kind. This is a response-format change.
- **`read_text` takes `maxLines`** (default 2000) and caps a response at 128 KB of text, reporting the
  cut through the existing `truncated`/`total` fields instead of returning an unbounded file.
- **Search results no longer carry a whole minified line.** A match line over 200 characters is cut
  and annotated with how many characters were dropped.
- **`search_regex` runs on the non-backtracking engine** where the pattern allows it, so a
  catastrophic pattern costs linear time rather than a two-second timeout per line; patterns needing
  backreferences or lookaround fall back to the backtracking engine with that timeout.
- **`get_symbol_source` returns every part of a partial declaration** instead of an arbitrary one.
- **`MsBuildBootstrap` prefers the MSBuild instance matching the running runtime's major version**
  rather than the highest installed, so a preview SDK on the machine no longer breaks workspace load.
- **`build` names a locked output file when it sees one**, pointing at `unload_workspace` instead of
  leaving MSB3021/MSB3027 to be read out of raw build output.

### Performance

- **Dead-code analysis no longer searches the whole solution per member.** `analyze` runs with
  `includeDeadCode` on by default and issued one solution-wide `FindReferencesAsync` for every private
  member — on a solution with thousands of private members, thousands of full-solution searches. A
  private member can only be referenced inside its containing type's declaring documents, so the
  search is scoped to those.
- **Searches no longer walk `.git`, `bin`, `obj` and `node_modules` before discarding them.** The walk
  prunes excluded directories as it descends instead of enumerating everything and filtering after,
  stops on the first NUL byte, and computes each file's relative path once instead of three times.
  `search_text` and `search_regex` additionally skip known-binary extensions without opening them;
  `find_files` still lists those files, because locating a `.png` is not the same as reading one.
- **Resolving a symbol id no longer compiles every project.** `SymbolLookup` narrows to the projects
  whose declaration index contains the name before asking for a compilation, falling back to the full
  set when the name cannot be derived from the id.
- **`DocumentLookup` compares file names before normalising paths**, replacing one `Path.GetFullPath`
  per document in the solution with one per same-named document.
- **Server GC and TieredPGO are enabled** for the server process, which holds Roslyn compilations.

### Fixed — test integrity

- **The token-budget test could not fail.** `get_file_outline` was asserted to cost less than *twice*
  the file it replaces, which passes even if the outline is larger than the file. The assertion is now
  a real budget — two thirds of the file — measured against a body-heavy fixture rather than an
  eighteen-line one. On that fixture the outline costs 261 tokens against 456 for the file: a 43%
  saving, well short of what the fully-qualified ids in every member line could allow.

## [0.3.1] - 2026-07-31

### Fixed

- **`replace_symbol` and `add_member` silently dropped every member after the first.**
  `SyntaxFactory.ParseMemberDeclaration` returns only the first member and reports the rest as
  diagnostics on the node, which were never inspected. A declaration holding four methods replaced one
  and discarded three, answering `replace_symbol applied` with `0 files changed` — an agent that did
  not re-read the file believed the edit had landed. Both tools now refuse a declaration that is not
  exactly one member, with `ERROR InvalidArgument` naming the parse errors.
- **A glob with a directory in it made `find_files` and `search_text` fail.** The glob went straight
  to `Directory.EnumerateFiles` as its `searchPattern`, which rejects `**` and path separators, so
  `**/Views/*.xaml` returned `ERROR InvalidArgument IOException: The filename, directory name, or
  volume label syntax is incorrect` instead of matching. Path-shaped globs are now matched against
  each file's workspace-relative path, with `**/` meaning "any directories or none", `*` and `?`
  confined to one segment; a bare glob such as `*.csproj` still matches on the file name.

### Changed

- **A bare glob now follows glob rules rather than Win32 wildcard rules.** Matching no longer goes
  through `Directory.EnumerateFiles`, so the DOS quirks it inherited are gone: `*.*` matches only
  names that contain a dot (it used to match every file, extensionless ones included), `Order?.cs`
  no longer matches `Order.cs` (`?` now requires exactly one character), and a trailing `.` is
  literal. Common globs — `*.cs`, `*`, `Order*.cs`, `*.c?` — are unaffected.

## [0.3.0] - 2026-07-31

### Added

- **`run_tests` reports statistics.** Every run now carries
  `passed= failed= skipped= total= durationMs= exitCode= elapsedMs=`, on green runs too.
- **`run_tests` selects what to run.** `test=` takes a fully-qualified test name or a class or
  namespace prefix, `filter=` still takes a raw VSTest expression, and passing both is refused with
  `ERROR InvalidArgument`. `noBuild=true` reuses the existing binaries, `includePassed=true` lists
  passing tests, `slowest=N` ranks the slowest, and `timeoutSeconds=` replaces the fixed 10-minute cap.
- **`rerun_failed`** re-runs only the tests that failed in the previous `run_tests` call.
- **`list_tests`** names the tests a project or solution contains without running them, with an
  optional `contains=` substring.

### Fixed

- **The server was unreachable on a large solution.** `serve` loaded the whole workspace before it
  started the stdio transport, so `initialize` went unanswered until the load finished. The MCP
  client cancels `initialize` after a fixed 60 s - which `MCP_TIMEOUT` does not raise - so a
  158-project solution failed to connect with `-32001 Request timed out` while small ones were fine.
  The transport now starts first and the workspace loads in the background: `initialize` answers in
  ~1 s regardless of solution size, and the first tool call that needs the workspace waits for the
  load to finish rather than reporting `WorkspaceNotLoaded`. A preload that fails is reported by
  `list_workspaces` instead of being lost.
- **`run_tests` counted output lines, not tests.** A run with 2 failures reported `5 failures`,
  because the header, the message and the final summary line each matched the failure regex. Counts
  now come from the run's TRX report.
- **`run_tests` dropped everything an agent needs to fix a test.** The exception type and message,
  xunit's `Expected:`/`Actual:` values and the whole stack trace were discarded, leaving
  `Error Message:` with nothing after it. Each failure now reports its message (capped at 12 lines)
  and one workspace-relative `file:line` frame, with framework frames skipped.
- **`run_tests` merged two tests that failed with the same message** into one line, and printed the
  run summary twice.
- **A filter that matched nothing looked like a green run** — `0 failures`, `exitCode=0`. It now says
  `WARNING no test matched filter '<expr>'; this is not a green run`.
- **A run that produced no results still printed a `0 failures` headline.** A missing project or a
  crashed runner now reports `FAILED …, no test results were produced` followed by the output tail.
- **`terse install` honours `CLAUDE_CONFIG_DIR`.** Claude Code reads `$CLAUDE_CONFIG_DIR/.claude.json`
  when that variable is set, so registering into `~/.claude.json` left the server invisible to the
  agent. The skill from `install --skill` follows the same directory (`$CLAUDE_CONFIG_DIR/skills`).
- **`terse doctor` verifies registration, not file existence.** The `clients` line now reports only
  clients whose config actually contains the `terse-sharp` entry, and names the config path it read.
  A config that is not valid JSON is reported as such instead of ending the whole diagnostic.
- **`terse install` with no `--client` no longer exits silently.** A client whose config directory
  does not exist yet is still registered, and a run that matches nothing says `no MCP clients matched`
  rather than printing an empty line.
- **A client config that is not valid JSON is skipped, not overwritten.** `install` and `uninstall`
  report `skipped <client> (not valid JSON: <path>)` and carry on with the other clients instead of
  ending on an unhandled parser exception; `doctor` reports the registered clients and the invalid
  files in the same line.

## [0.2.2] - 2026-07-30

### Changed

- The README and NuGet README license sections just say MIT and link the licence file.

## [0.2.1] - 2026-07-30

### Changed

- **`find_dead_code` is gone; `analyze` reports dead code itself.** One call now returns compiler
  diagnostics, analyzer diagnostics and dead code in a single deduplicated list. Unreferenced private
  members appear as `TERSE001` in category `DeadCode`, alongside the compiler's own unused-field and
  unreachable-code hints, and can be isolated with `ids=TERSE001`. Pass `includeDeadCode=false` to
  skip the reference scan on a very large solution.
- README and the NuGet README are in sync; the keyword blob is gone and the license section reads
  like one.

## [0.2.0] - 2026-07-30

Doubles the tool surface from 26 to 52, all Roslyn-only.

### Added

- **Analysis and cleanup, without any external tool or licence** — `analyze` runs the compiler plus
  every analyzer the project already references, down to `info` and `hidden` severity that a normal
  build hides; `format` applies the Roslyn formatter to your `.editorconfig`; `cleanup` removes
  unused `using` directives, sorts the rest System-first and reformats; `find_dead_code` reports
  unreferenced private members, unused fields and unreachable code.
- **Refactorings** — `extract_interface`, `move_type_to_file`, `move_type_to_namespace`,
  `change_signature`, and `undo_last_change` backed by a 10-deep solution snapshot history.
- **Projects and solutions** — `solution_projects`, `solution_add_project`, `solution_remove_project`
  with full `.slnx` support, `project_create`, `project_properties`, `project_set_property`,
  `project_add_reference`, `project_remove_reference`, and Central-Package-Management-aware
  `package_list` / `package_add` / `package_remove`.
- **XAML** — `xaml_outline`, `xaml_names`, `xaml_resources`, `xaml_bindings`, `xaml_validate` and
  `xaml_find`, with WPF, Avalonia, WinUI and MAUI dialect detection. Validation reports duplicate
  `x:Key` and `x:Name` and unresolved `StaticResource` references.
- **Token-budget suite** — the response sizes advertised in the README are now asserted in CI rather
  than estimated.

### Changed

- Debugging and profiling are dropped from the roadmap. A debugger needs a live session and a
  profiler needs a trace host; both are separate products.

## [0.1.1] - 2026-07-30

### Fixed

- The NuGet package README rendered as literal HTML markup on nuget.org. The repository README is
  written with centred HTML for GitHub, which nuget.org's renderer does not support, so the package
  now ships a dedicated pure-Markdown README with absolute links.
- Releases authenticate to nuget.org with **trusted publishing** (GitHub OIDC) rather than a stored
  API key. The release job runs in the `production` environment with `id-token: write`.
- The release action took its tag from `github.ref`, so a `workflow_dispatch` run would have created
  a GitHub release named after the branch instead of the tag. The tag is resolved once for both
  triggers and passed explicitly, which also fixes the prerelease flag on dispatched runs.
- `PathBoundary` compared paths case-insensitively on every platform. On Linux, where the file system
  is case-sensitive, that widened containment: `/repo` would accept a path under `/REPO`. Comparison
  is now ordinal on Linux and case-insensitive elsewhere.
- `SECURITY.md` claimed `--read-only` removes the mutating tools; it refuses them at call time.

## [0.1.0] - 2026-07-30

First release. A Roslyn-backed MCP server that lets a coding agent navigate, read, edit and refactor
a .NET solution semantically instead of reading whole files.

### Added

- **26 MCP tools** over stdio:
  - workspace — `load_workspace`, `workspace_status`, `list_workspaces`, `unload_workspace`, `list_projects`
  - navigation — `search_symbols`, `get_symbol`, `get_file_outline`, `get_type_outline`, `get_symbol_source`, `find_usages`, `find_implementations`
  - diagnostics — `get_diagnostics`
  - editing — `replace_symbol_body`, `replace_symbol`, `add_member`, `delete_symbol`, `rename_symbol`
  - files — `read_text`, `write_text`, `edit_text`, `find_files`, `search_text`, `search_regex`
  - build — `build`, `run_tests`
- **Symbol addressing** by Roslyn `DocumentationCommentId`, so edits survive line drift.
- **Multi-workspace registry** with LRU eviction, git worktree and branch awareness, and an explicit
  `AmbiguousWorkspace` error instead of guessing between checkouts of one repo.
- **Compact responses** — one record per line, explicit `truncated`/`total`, `EXACT`/`HEURISTIC`
  confidence tag on every record.
- **Edit safety** — `dryRun`, unified-diff-only responses, rollback when an edit introduces a new
  compile error, `allowErrors` to opt out, workspace-root containment on every path.
- **`terse` global tool** with `serve`, `install`, `uninstall` and `doctor` commands that write MCP
  client configuration directly, plus `install --skill` for the agent skill.
- **75 tests** — 29 unit and 46 E2E, where each E2E test drives a real server process over the real
  stdio transport against a real solution and asserts response values.

### Known gaps

XAML tooling, ReSharper command-line-tools integration, project/solution/package editing, the
content-addressed index, the trigram text index, debug and profiling modules, and the token/latency
benchmark harnesses are specified but not implemented.

[Unreleased]: https://github.com/amusleh-spotware-com/terse-sharp/compare/v0.91.0...HEAD
[0.91.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.91.0
[0.90.2]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.90.2
[0.90.1]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.90.1
[0.90.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.90.0
[0.89.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.89.0
[0.88.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.88.0
[0.87.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.87.0
[0.86.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.86.0
[0.85.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.85.0
[0.84.1]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.84.1
[0.84.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.84.0
[0.83.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.83.0
[0.82.1]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.82.1
[0.82.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.82.0
[0.81.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.81.0
[0.80.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.80.0
[0.79.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.79.0
[0.78.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.78.0
[0.77.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.77.0
[0.76.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.76.0
[0.75.1]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.75.1
[0.75.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.75.0
[0.74.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.74.0
[0.73.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.73.0
[0.72.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.72.0
[0.71.1]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.71.1
[0.71.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.71.0
[0.70.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.70.0
[0.69.1]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.69.1
[0.69.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.69.0
[0.68.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.68.0
[0.67.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.67.0
[0.66.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.66.0
[0.65.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.65.0
[0.64.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.64.0
[0.63.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.63.0
[0.62.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.62.0
[0.61.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.61.0
[0.60.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.60.0
[0.59.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.59.0
[0.58.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.58.0
[0.57.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.57.0
[0.56.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.56.0
[0.55.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.55.0
[0.54.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.54.0
[0.53.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.53.0
[0.52.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.52.0
[0.51.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.51.0
[0.50.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.50.0
[0.49.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.49.0
[0.48.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.48.0
[0.47.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.47.0
[0.46.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.46.0
[0.45.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.45.0
[0.44.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.44.0
[0.43.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.43.0
[0.42.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.42.0
[0.41.1]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.41.1
[0.41.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.41.0
[0.40.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.40.0
[0.39.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.39.0
[0.38.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.38.0
[0.37.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.37.0
[0.36.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.36.0
[0.35.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.35.0
[0.34.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.34.0
[0.33.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.33.0
[0.32.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.32.0
[0.31.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.31.0
[0.30.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.30.0
[0.29.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.29.0
[0.28.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.28.0
[0.27.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.27.0
[0.26.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.26.0
[0.25.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.25.0
[0.24.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.24.0
[0.23.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.23.0
[0.22.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.22.0
[0.21.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.21.0
[0.20.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.20.0
[0.19.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.19.0
[0.18.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.18.0
[0.17.1]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.17.1
[0.17.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.17.0
[0.16.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.16.0
[0.15.2]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.15.2
[0.15.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.15.0
[0.14.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.14.0
[0.13.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.13.0
[0.12.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.12.0
[0.11.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.11.0
[0.10.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.10.0
[0.9.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.9.0
[0.8.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.8.0
[0.7.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.7.0
[0.6.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.6.0
[0.5.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.5.0
[0.4.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.4.0
[0.3.1]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.3.1
[0.3.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.3.0
[0.2.2]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.2.2
[0.2.1]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.2.1
[0.2.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.2.0
[0.1.1]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.1.1
[0.1.0]: https://github.com/amusleh-spotware-com/terse-sharp/releases/tag/v0.1.0
- **`package_add` refuses when Central Package Management sits above the workspace root.** Bounding
  the lookup fixed the escape, but left a worse failure available: with the file out of reach the
  tool would have written `<PackageReference Include="X" Version="Y" />` into a CPM-managed project,
  which is an NU1008 build break reported as a successful diff. It now says where the file is and
  what to do instead. Loading the workspace at the repository root restores the normal behaviour.
