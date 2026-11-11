# REZONANCE - engine self tests

- run at (UTC): 2026-11-11 20:33:16
- unity: 6000.6.0f1

## Ids and slugs - PASS (7 ok, 0 bad)

- ok   slug of a Cyrillic title [belaya-komnata]
- ok   slug keeps digits and hyphens [kontur-3]
- ok   pure punctuation slug falls back [[untitled]]
- ok   scene part [act1.belaya-komnata]
- ok   branch part [act1.belaya-komnata.chto-vy-mne-vveli]
- ok   local part [d1]
- ok   missing parts stay empty [act1.only]

## Condition grammar - PASS (14 ok, 0 bad)

- ok   empty expression is no gate [got false]
- ok   seen by node id [got false]
- ok   seen of an unknown node [got true]
- ok   flag text compare [got false]
- ok   numeric compare [got false]
- ok   negation [got false]
- ok   conjunction [got false]
- ok   disjunction [got false]
- ok   parentheses [got false]
- ok   bare identifier reads a flag [got false]
- ok   chosen index of a menu [got false]
- ok   unknown name is an error [no error reported]
- ok   broken syntax is an error [no error reported]
- ok   null source is false, not a crash

## Flag ledger - PASS (11 ok, 0 bad)

- ok   int round trip [2]
- ok   increment [5]
- ok   string value [torn]
- ok   check is truthiness
- ok   bool value
- ok   chosen menu holds the index [1]
- ok   chosen option is a bool flag [1]
- ok   choice list grew [1]
- ok   clone is independent [torn]
- ok   entries round trip [5/torn]
- ok   entries are sorted

## Game state serialization - PASS (4 ok, 0 bad)

- ok   scalars survive [act1.belaya-komnata.intro.d3/En]
- ok   seen list survives [1]
- ok   choices survive [b1]
- ok   flags survive [torn/7]

## Localization tables - PASS (15 ok, 0 bad)

- ok   plain row [One]
- ok   quoted comma stays one field [Two, with comma]
- ok   comment key ignored
- ok   BOM header row is not stored as a translation [1 rows]
- ok   russian node text [Текст реплики]
- ok   russian mode keeps the second row [Вторая]
- ok   translated node switches [Second line]
- ok   empty translation falls back to russian [Текст реплики]
- ok   interface key is english [Save]
- ok   interface key without an english row keeps russian [Загрузить]
- ok   unknown key returns itself [ui.does.not.exist]
- ok   switching back restores russian [Текст реплики]
- ok   placeholder row is filled [Слот 3]
- ok   placeholder mid-row is filled [Время в игре: 0:10]
- ok   row without a token survives its arguments [Сохранить]

## Parser on a synthetic act - PASS (17 ok, 0 bad)

- ok   one scene [1]
- ok   four branches [4]
- ok   one menu [1]
- ok   one conditional marker [1]
- ok   screen text node found [1]
- ok   menu has options [3]
- ok   quoted heading resolves on the normalized rung [normalized]
- ok   plain heading resolves on the exact rung [exact]
- ok   quoted option matches the quoted heading [act1.testovaya-stsena.perevernite vs act1.testovaya-stsena.perevernite]
- ok   unmatched option stays unresolved [unresolved]
- ok   unresolved option is reported
- ok   resume branch is written [act1.testovaya-stsena.epilog]
- ok   scene slug is transliterated [act1.testovaya-stsena]
- ok   conditional keeps a bind token [no BIND: marker in conditionExpr]
- ok   dialogue speaker is captured [speaker missing]
- ok   no duplicate ids [0 duplicates]
- ok   parsing is deterministic [second parse differs]

## Importer against the act file - PASS (10 ok, 0 bad)

- ok   scenes [63 vs 63]
- ok   branches [521 vs 521]
- ok   menus [111 vs 111]
- ok   conditional markers [79 vs 79]
- ok   mini games [12 vs 12]
- ok   screen text lines [54 vs 54]
- ok   unique ids [0 duplicates]
- ok   every node id parses back
- ok   unresolved options are counted [31 unresolved, 13 fuzzy, 0 manual of 404 options]
- ok   parsing is deterministic [second parse differs]

## Menu option bindings - PASS (9 ok, 0 bad)

- ok   authored target wins [manual -> act1.testovaya-stsena.perevernite]
- ok   manual mode is reported [manual]
- ok   manual count [1]
- ok   unknown target falls back and is reported [no stale issue]
- ok   fallback still resolves or reports unresolved
- ok   bindings file round trip [1]
- ok   audit counts options [3]
- ok   audit counts authored [1]
- ok   audit finds no stale rows [0]

## Menu bindings by wording - PASS (17 ok, 0 bad)

- ok   the third option is unresolvable without a row [3]
- ok   a row with no ids resolves the option [manual-label]
- ok   the wording match reports its mode [manual-label]
- ok   the wording match takes the authored branch [act1.testovaya-stsena.sdelayte-vid-chto-nichego-ne-bylo]
- ok   a row without ids is not counted stale [0]
- ok   the audit sees the wording match [1]
- ok   promote writes the ids back once [1]
- ok   the row now carries the option id [act1.testovaya-stsena.intro.m001-o3]
- ok   the row now carries the branch id [act1.testovaya-stsena.sdelayte-vid-chto-nichego-ne-bylo]
- ok   after promote the fast path is used [manual]
- ok   a wording row with a missing heading is reported [no stale issue]
- ok   and the option stays unresolved
- ok   an override row beats the title ladder [manual-override-label -> act1.testovaya-stsena.sdelayte-vid-chto-nichego-ne-bylo]
- ok   the override mode is reported [manual-override-label]
- ok   an ordinary row cannot override the ladder [normalized]
- ok   a duplicated heading is ambiguous, not guessed [2]
- ok   an unknown heading yields nothing [0]

## Substring ranking - PASS (2 ok, 0 bad)

- ok   the closest heading wins over the first one [contains:2 -> act1.kvitantsiya-za-vozdukh.masterskie-gde-chinyat-priemniki-i-utyugi]
- ok   the multi-match is visible in the mode [contains:2]

## Conditional bindings - PASS (9 ok, 0 bad)

- ok   marker exists [none]
- ok   expression applied [1]
- ok   node carries the authored expression [flag("hand") == "torn"]
- ok   unbound marker defaults to true [1]
- ok   strict mode leaves it unbound [0/1]
- ok   plain wording becomes a flag term [flag("vy-uzhe-rvali-ruku")]
- ok   negation flips the term but keeps one state name [!flag("vy-rvali-ruku")]
- ok   quoted wording resolves to a real option id [chosen("act1.testovaya-stsena.intro.m001-o1") vs chosen("act1.testovaya-stsena.intro.m001-o1")]
- ok   a phrase with no option falls back to a flag term [flag("nichego-podobnogo")]

## Repeat question gives another reply - PASS (28 ok, 0 bad)

- ok   the wording is recognised as a repeat [read as a world fact]
- ok   a plain world fact is not [read as a repeat]
- ok   the term counts entries into one branch [flag("visit.act1.s.b") > 1]
- ok   a marker without a branch gets no term [[]]
- ok   the answer branch exists [act1.povtornaya-stsena.sprosit-pro-ryvok]
- ok   the variant marker parsed [none]
- ok   the marker reports the branch it gates [act1.povtornaya-stsena.sprosit-pro-ryvok vs act1.povtornaya-stsena.sprosit-pro-ryvok]
- ok   the line after the marker is its own node [no node carrying "Второй ответ"]
- ok   the expression binds [1]
- ok   the gated line inherits the marker expression [flag("visit.act1.povtornaya-stsena.sprosit-pro-ryvok") > 1]
- ok   the first ask answers once [Ирена: "Первый ответ подробно."]
- ok   the second ask changes the reply [Ирена: "Первый ответ подробно.", Ирена: "Второй ответ, короче."]
- ok   the counter the term reads really exists [flag("visit.act1.povtornaya-stsena.sprosit-pro-ryvok") answered false after two entries]
- ok   the question menu parsed [2]
- ok   both options found their branch [exact / exact]
- ok   the flag is read from the bindings file [lost on the second parse]
- ok   a question-shaped label reads as a question [Спросить про рывок]
- ok   an action label is not [Промолчать]
- ok   and the question rule really hands the menu back [return]
- ok   the plain answer of the pair still steps [advance]
- ok   the rule's decisions are listed for the report [1]
- ok   an authored tick is not counted as the rule [the binding was credited to the machine]
- ok   the scene stops on the menu [act1.stsena-s-voprosom.intro.m001]
- ok   asking brings the same menu back [act1.stsena-s-voprosom.intro.m001]
- ok   asking does not spend the next beat [the scene moved on behind the answer]
- ok   asking twice stacks one return, not two [act1.stsena-s-voprosom.intro.m001]
- ok   an action moves the scene on [the ending never played]
- ok   the menu never comes back after the scene moved [pending False, ended True]

## Choice semantics (brackets, flows, badges) - FAIL (35 ok, 1 bad)

- ok   the bracketed menu parsed [8]
- ok   the bracket is metadata, not wording [Что вы мне ввели?]
- ok   a capital letter does not hide a marker [Забрать сканер. / return]
- ok   the cut label is what the ladder matched [normalized / normalized]
- ok   (продолжить) on a question is a step [advance]
- ok   that override is listed for the author [1]
- ok   a marked step is not counted as the rule's guess [the bracket was credited to the machine]
- ok   an unknown bracket stays on screen [Спросить ещё раз (подождать)]
- ok   an unknown bracket is reported [1]
- ok   (назад) closes this list [back]
- ok   a back option is not an unresolved route [exit -> ]
- ok   and the ladder reported nothing [0 option(s) left without a branch]
- ok   a bare question hands the menu back [return]
- ok   a bare statement stays a step [advance]
- ok   the rule signed for both of them [2]
- ok   the author signed for the rest [5 / 1]
- ok   every option carries a drawable badge
- ok   a question reads as a question [speech]
- ok   hands-on is hands-on [hand]
- ok   with the rule off a question steps [advance]
- ok   a bracket survives the rule being off [return]
- ok   an older question tick still returns with the rule off [return]
- ok   the binder overrules the rule [advance]
- ok   but not the author's bracket [return]
- ok   a stored act answers through the legacy bool [FlowOrDefault drifted]
- ok   the corner mark follows the flow [corner table]
- ok   the outer menu parsed with a sub-list [2]
- ok   the scene stops on the outer list [act1.stsena-s-podmenyu.intro.m001]
- ok   the sub-list opened [act1.stsena-s-podmenyu.sprosit-pro-ryvok.m001]
- ok   the sub-list carries exactly one way back [1]
- ok   every option of the sub-list reaches the player live [2 flag(s) for 2 option(s)]
- ok   an inner question hands the inner list back [act1.stsena-s-podmenyu.sprosit-pro-ryvok.m001]
- FAIL back closes the sub-list and lands on the outer one [act1.stsena-s-podmenyu.sprosit-pro-ryvok.m001]
- ok   backing out spends the entry it was given, it does not stack another [resume is (none)]
- ok   an answer is a decision, backing out is not [the ledger counts the way back as a choice]
- ok   and the answer the player read stayed in the journal [the answer never reached the backlog]

## Choice icons (prototype glyphs) - PASS (18 ok, 0 bad)

- ok   every badge and every mark the vocabulary names is drawn [18 of 18]
- ok   every glyph is rasterised on the square drawing grid [64 px]
- ok   no glyph paints an empty plate
- ok   no glyph paints a filled plate
- ok   a key is rasterised once and shared after that [two plates for one glyph]
- ok   a key outside the vocabulary draws nothing
- ok   an empty key draws nothing [an empty key painted something]
- ok   the legacy bool reaches the same corner [CornerOf drifted]
- ok   the list built one glyph pair per option [8 + 8 for 8 rows]
- ok   every tile draws what its own option says
- ok   a question offers the list again [vn_choice_icon_return]
- ok   a step forward carries no mark and shows no slot [clean]
- ok   the way back looks like the way back [vn_choice_icon_back]
- ok   the row is wide enough for the layout to mean anything [1872 px]
- ok   the badge sits left of the caption, not on it [-858 against -858]
- ok   the mark sits right of the caption [892 against 896]
- ok   the caption keeps most of the row [1750]
- ok   both glyphs live inside the row [-892 .. 926]

## Choice layout - PASS (14 ok, 0 bad)

- ok   a bounded band is what the reference screen actually has [262 .. 924 = 662]
- ok   eight answers keep the comfortable row and stay inside the band [64 px, 554 of 662]
- ok   ten answers fit once the box has lent its height [60.8 px, 661 of 662]
- ok   a row never goes under the touch floor - such a list scrolls instead [44 px needs 1494]
- ok   the same seam the bootstrap binds is the one the screens use [open]
- ok   a question makes the reading box give up its spare height [420 -> 176]
- ok   the list starts where the box leaves off [262 against 262]
- ok   the band stops under the HUD strip, whatever the window [924]
- ok   every one of the ten rows lies inside the band
- ok   no row is thinner than a finger
- ok   closing hands the height back and fires the hook once more [420, open,close]
- ok   thirty rows overflow the band instead of the screen [1494 in 662]
- ok   the focused last row is dragged into sight [-331 .. -287 in -331 .. 331]
- ok   the list really moved: the first row is now out of sight above [1119]

## Staging overlay merge - PASS (15 ok, 0 bad)

- ok   node row wins the backdrop [bg_room_close]
- ok   scene row supplies what the branch omits [1.5]
- ok   branch portraits are inherited [1]
- ok   node row can hide portraits
- ok   audio merges across rows [2]
- ok   loop flag survives the merge [True/False]
- ok   unknown node gets empty cues
- ok   null node never throws
- ok   speaker map builds a portrait [por_irena_neutral]
- ok   unknown label is ambient
- ok   name key defaults to the slug [name.irena]
- ok   Cyrillic spelling reaches the character id [gloriya -> gloria]
- ok   and the staged slot with it [Center]
- ok   the yo spelling keeps its id [semen -> semen]
- ok   an unknown label stays a placeholder [Ambient]

## Delivery brief to portrait - PASS (16 ok, 0 bad)

- ok   a whisper is a soft face [soft]
- ok   through the teeth is an angry face [angry]
- ok   the brief reaches the portrait key [por_irena_soft]
- ok   and keeps the staged slot [Left]
- ok   an undrawn emotion falls back to the authored one [por_irena_neutral]
- ok   an authored token reaches the emotion [tired]
- ok   and an undrawn emotion still needs art before it is used [por_irena_neutral]
- ok   the day the artist delivers the plate the brief wins again [por_irena_tired]
- ok   the staged emotion outranks the brief [por_irena_angry]
- ok   a brief with no token keeps the default face [por_irena_neutral]
- ok   a voice without an identity gets no portrait
- ok   a character with no slot stays unstyled until staging says otherwise
- ok   a forced slot styles an unslotted character
- ok   the node overload reads speaker and brief [soft]
- ok   a node without a brief resolves to its default
- ok   null node is neutral, not an exception

## Mini-game host declares what the script uses - PASS (9 ok, 0 bad)

- ok   an unknown id is not available
- ok   a declared stub becomes available
- ok   declared ids are listed sorted [mg_act1_scene_intro_1, mg_act1_scene_turned_2]
- ok   empty id is never available
- ok   a real game is available too
- ok   dropping a real game makes it unknown again
- ok   dropping a stub declaration makes it unknown again
- ok   clearing leaves the real registrations alone
- ok   an empty id completes at once with false [True/False]

## Save slot rules - PASS (9 ok, 0 bad)

- ok   slot_0 and slot_11 are manual
- ok   slot_12 is out of range
- ok   autosave is a system slot
- ok   quicksave is a system slot
- ok   manual is not system
- ok   slot ids cannot escape the folder [C:/Users/Alex/AppData/LocalLow/DefaultCompany/Rezonance\Rezonance\saves\evil.json]
- ok   manual slot count [12]
- ok   autosave generations [3]
- ok   history ids rotate [autosave_3]

## Backlog search and copy - PASS (23 ok, 0 bad)

- ok   an empty query keeps every spoken line [4]
- ok   a null entry is skipped, not matched
- ok   the word is found inside the text [2]
- ok   the match ignores case [n1,n2]
- ok   the speaker name answers to a query [2]
- ok   a word nobody says matches nothing [0]
- ok   the filter refills the list it was given [1]
- ok   no history is no matches
- ok   a missing list is not written to
- ok   reading order survives the filter [n1]
- ok   an empty query matches every line
- ok   a missing line matches nothing
- ok   a textless line answers only to its speaker
- ok   copy puts one entry on each line [Оператор: Не подходи к шлюзу. / Глория: Шлюз держится на честном слове. / Три удара в металл.]
- ok   copy prefixes the speaker [Оператор: Не подходи к шлюзу.
Глория: Шлюз держится на честном слове.
Три удара в металл.]
- ok   a narration line is copied without a colon [Оператор: Не подходи к шлюзу.
Глория: Шлюз держится на честном слове.
Три удара в металл.]
- ok   a line nobody spoke is not copied [Оператор: Не подходи к шлюзу.
Глория: Шлюз держится на честном слове.
Три удара в металл.]
- ok   an empty history copies nothing
- ok   a zero count copies nothing
- ok   a window past the end is clamped [Три удара в металл.]
- ok   a negative start is clamped to the first line [Оператор: Не подходи к шлюзу.]
- ok   no query reads as an empty story [ui.backlog.empty]
- ok   a failed search reads as a failed search [ui.glossary.empty]

## Voice score - FAIL (36 ok, 1 bad)

- ok   every portrait emotion has a mode [0 without a mode]
- ok   the score invents no emotion of its own [0 extra rows]
- ok   sixteen emotions, sixteen rows [16/16]
- ok   every mode names one of the three articulations [0 wrong]
- ok   every mode walks at least two steps [0 monotone rows]
- ok   no mode leaps further than two octaves [0 steps out of reach]
- ok   every character plays an instrument that exists [0 wrong]
- ok   every open string sits inside its own baked range [0 outside]
- ok   the operator owns the open E of the bass [bass 40]
- ok   gloria owns the open E of the ukulele, two octaves up [ukulele 64]
- ok   anger plays the same string lower [35]
- ok   tenderness plays it higher [47]
- ok   a blank delivery has no intonation to lose [the mode wanders]
- ok   a mark takes the cadence of the mode, not the next step [47 vs 41]
- ok   a window too narrow clamps instead of going silent [the note left the instrument]
- ok   an unscored character is not given a note
- ok   an emotion the score does not know plays neutral [vo_ukulele_71_plain]
- ok   a cue names instrument, note and articulation [vo_ukulele_64_plain]
- ok   the readout shows the note the score will play
- ok   the readout clamps a root outside the bank like the score does [vo_ukulele_95_plain]
- ok   an instrument with no bank has no readout either
- ok   the reachable bank is listed once per note [0 duplicates]
- ok   every note the score can ask for is baked as a clip [0 missing, first  of 727]
- ok   the voice bus has a slot for every string that can ring at once [5 strings at once, pool 6, longest vo_bass_28_mellow]
- ok   a spoken line plucks a run of notes, not one beep [11]
- ok   the whole line stays in the mode and the string it started on [0 cues outside angry]
- ok   the line never leaves the operator's instrument [Voice:vo_bass_35_sharp]
- ok   the full stop of a line is the cadence of its mode [vo_bass_47_plain / 2 notes]
- ok   a character nobody scored stays silent [0]
- ok   nobody in the cast is left without a note [0 voiceless of 31]
- ok   every family of the palette has at least one string in the code table [8 of 8, first empty ]
- ok   every voice in the score owns its own first note [0 collisions, 31 distinct, first ]
- FAIL the roster on disk gives every character their own string [1 collisions across 13 rows, first bartender = player (vo_nylon_45_plain)]
- ok   narration has no voice to give it [0]
- ok   the switch stops the score without rewiring the engine [8 of 8]
- ok   a clock that never moves is not allowed to strobe [1]
- ok   whitespace never sounds [0]

## Voice timbre - FAIL (17 ok, 1 bad)

- ok   a settings file that says nothing means the synthesised bank [0]
- ok   the switch changes only the prefix of the cue [vo_ / vr_]
- ok   both banks hold the same number of notes [727 vs 727]
- ok   the pack holds a part of the palette and owes the rest to the synth [3 recorded, 5 synthesised, 286 cues owed, first hole ]
- ok   a family the pack does not hold keeps playing from the synthesised bank [0 ask a bank that does not exist, first ]
- ok   every cue the switched engine asks for is on disk [0 absent, first ]
- ok   a recording answers to the note the score asked for [0 off, first ]
- ok   the switch does not move a character to another string [0 rows moved, first ]
- ok   every note the score can ask for is baked in the synthesised bank [0 missing]
- ok   the switched score never asks for a clip that is not on disk [0 missing, first ]
- ok   the recorded bank is a recording, not a copy of the synth [1 of 286 byte-identical, first vo_bass_34_sharp]
- ok   Unity has imported the recordings it is asked to play [0 of 11 unusable, first ]
- ok   every family is either recorded by the pack or declared synthesised [0 misfiled, first ]
- ok   the family table names no instrument the score does not have [0 rows of nothing]
- ok   the synthesised declaration names no instrument the score does not have [0 rows of nothing, first ]
- ok   a string outside the baked window is heard at its edge [200 -> vr_ukulele_95_plain, 95 -> vr_ukulele_95_plain, 10 -> vr_ukulele_52_plain]
- ok   the code table gives every character their own string [0 pairs, first ]
- FAIL the roster on disk gives every character their own string [1 pairs, first bartender and player]

## Character roster - PASS (35 ok, 0 bad)

- ok   without the table the plate uses the naming rule [por_irena_angry, por_irena_neutral]
- ok   a line nobody speaks has no face to ask for [keys offered]
- ok   without the table the stage keeps the overlay's own key
- ok   a row answers to its label, to its slug and to its id [lookups disagree]
- ok   a name the cast does not list is nobody [a row answered]
- ok   the authored chat face is the first try [por_irena_gnev, por_irena_angry, por_irena_neutral]
- ok   the naming rule stays behind it as the second try [por_irena_gnev, por_irena_angry, por_irena_neutral]
- ok   an emotion nobody drew borrows the neutral face [por_irena_tense, por_irena_neutral]
- ok   the chat list never repeats a key [por_irena_gnev, por_irena_angry, por_irena_neutral]
- ok   an empty scene cell defers to the staging overlay
- ok   an authored scene cell wins over the staging key [por_irena_pechat_standing]
- ok   a row without art rows asks for nothing [a key answered]
- ok   the table says who speaks with what string [nylon 64]
- ok   a half-authored voice row is not a voice
- ok   an instrument that was never baked leaves the code table in charge [bass then bass]
- ok   a row the code table never lists still gets a string [vo_ukulele_60_plain]
- ok   an enabled scene hands the cast table to the game [Assets/Rezonance/Data/VNCharacterRoster.asset <- Assets/Rezonance/Scenes/VN_Boot.unity]
- ok   a row edited in place is heard without a restart [vo_nylon_64_plain then vo_ukulele_71_plain]
- ok   putting the row back puts the voice back too [vo_nylon_64_plain]
- ok   an instrument name the bank does not have is kept, not guessed [piano]
- ok   the popup lists exactly the instruments the bank is baked for [8 choices, 8 baked]
- ok   a written instrument lands on the popup or is left where it was [bass, piano]
- ok   a name the bank has no clips for stays in the free-text cell [piano]
- ok   an asset written before the popup is still read and can be moved onto it [nylon]
- ok   the player plucks the note of a table-only character [7]
- ok   no name the score already knew is lost by the table [0 lost]
- ok   the voice list reports the rows as well as the code table [anonka missing]
- ok   the plate reserves a corner for the face [68 inset, 480 plate]
- ok   the face lives inside the name plate, so hiding the UI hides it too [under SpeakerPlate]
- ok   a face is asked for with the label and the emotion of the line [[ИРЕНА] [angry]]
- ok   the face the presentation answers with is what the corner shows [corner empty]
- ok   the name never crosses the face [they share pixels]
- ok   a speaker with no face drawn gets an empty corner, not a box [a sprite stayed]
- ok   narration shows no face [the corner stayed lit]
- ok   a provider that throws is not allowed to break the frame [the render did not survive]

## Project independence - PASS (16 ok, 0 bad)

- ok   no source file names a user folder [clean]
- ok   the project root is the folder that holds Assets [E:/Study/Unity/Rezonance]
- ok   a path outside Assets resolves inside the project [E:/Study/Unity/Rezonance/Source/act.md]
- ok   a rooted or empty path is never inside the project [Z:/ and empty both answered inside]
- ok   an in-project path round trips [Source/act.md]
- ok   the importer reads the copy the project carries [Source/Resonance_ACT_1_Readable_V9.md]
- ok   the project carries its act source [Source/Resonance_ACT_1_Readable_V9.md]
- ok   the project carries its staging document [Docs/Resonance_ACT_1_UNITY_V1.json]
- ok   the project carries its smoke expectations [Docs/_smoke_emotion_expect.tsv]
- ok   the project carries its contour root [Tools/paths.cjs]
- ok   the contour addresses the project from its own folder [no absolute project path in Tools/]
- ok   the voice lab finds a pack inside the project [E:/Study/Unity/Rezonance/SamplePack]
- ok   the pack holds every family the score names [0 family folder(s) missing in E:/Study/Unity/Rezonance/SamplePack]
- ok   the pack is a pack, not a placeholder folder [1038 mp3 under SamplePack]
- ok   the desk copy and the project copy are in step [no authoring folder on this machine - nothing to compare]
- ok   the built act was imported from the copy in the project [act1.json built from 1beb3c3b4014, Source/ holds 1beb3c3b4014]

## UI layout contracts - PASS (19 ok, 0 bad)

- ok   the menu group controls both axes [True/True]
- ok   a menu row gets a touch-sized height [560x64]
- ok   a menu row keeps the column width [560]
- ok   the caption fills the row it lives in [64]
- ok   a card wall replaces the list layout group [ok]
- ok   one GameObject carries one layout group [1]
- ok   a grid cell is sized [210]
- ok   the scroll list still sizes its content
- ok   an uncontrolled axis collapses a stretched child to nothing [0x400]
- ok   a slider row hands back its read-out label [Value under SliderRow_ui_settings_master]
- ok   a 16:9 canvas keeps the designed HUD chip [112]
- ok   a portrait canvas shrinks the HUD chips [81.116]
- ok   the shrunk HUD strip fits the portrait canvas [899.16 of 899.16]
- ok   a HUD chip never goes below the touch floor [64]
- ok   a canvas that has not measured yet keeps the designed chip
- ok   the event system is reused, never duplicated [1 before, 1 after]
- ok   the canvas width helper follows the scaler's geometric match [1920 vs 1920 at 1280x720]
- ok   at match zero the helper answers the reference width [1920]
- ok   at match one the helper fits the height [1920 for 1280x720]

## Reveal and click targets - PASS (10 ok, 0 bad)

- ok   a reveal starts with nothing on screen [0/76]
- ok   a reveal writes the line it is about to hide [The first click of a line may only finish its reveal, never the line itself.]
- ok   a line already on screen is re-capped, not left whole [0]
- ok   finishing shows every character [76/76]
- ok   an old reveal window still caps a new, longer line [76/133]
- ok   the controls screen has a close button and a scroll list [ok]
- ok   the close button is the last sibling of the panel [2/3]
- ok   the scroll viewport does not cover the close button [-64/390]
- ok   a screen pushed twice is stacked once [2]
- ok   one close takes the screen away [top=second depth=1]

## Reading surface - PASS (12 ok, 0 bad)

- ok   the first line of a wrapped paragraph keeps its place [145.79 vs 145.79]
- ok   a wrapped paragraph adds its lines below [1/2]
- ok   an ordinary line is not shrunk [38]
- ok   the longest paragraph of the act shrinks instead of leaving the box [22.65 px, 301.016 of 304]
- ok   shrinking stops above the readable floor [22.65]
- ok   the body band starts under the speaker plate [372 vs 376]
- ok   the choices list starts above the hint over the reading panel [506]
- ok   the mode chip shares the plate band, not the text band [chip bottom 392 vs band top 372]
- ok   the settings panel names the instant-text switch [caption [ui.settings.instant_text], toggles 7]
- ok   the instant-text caption exists in the tables [[ui.settings.instant_text]]
- ok   only leaving the panel and releasing skip survive a text field [OpenMenu,CloseMenu,SkipHoldEnd]
- ok   every search field has a text viewport to drag inside [2 fields, 0 without one]

## Controls reference - PASS (23 ok, 0 bad)

- ok   four sections [4]
- ok   section 1 has a title
- ok   section 2 has a title
- ok   section 3 has a title
- ok   section 4 has a title
- ok   rows collected [18]
- ok   every strip key resolves to a row [7]
- ok   canonical interface keys collected [119]
- ok   every table row names a documented key
- ok   literal key text passes through [Esc]
- ok   localizable key text asks the localizer [no localizer bound, so the key itself is the fallback]
- ok   input has a key map [15]
- ok   Shift is a hold, not a latch [LeftShift = SkipHoldStart]
- ok   Backspace hops to the next choice [Backspace = SkipToChoice]
- ok   dot hides the interface [Period = HideUi]
- ok   slash opens the controls screen [Slash = OpenHelp]
- ok   escape and tab open the menu [Tab = OpenMenu]
- ok   F5 and F9 are the quick slots [F9 = QuickLoad]
- ok   H, J and F1 open their screens [F1 = OpenSettings]
- ok   Ctrl and F are auto and fast [F = ToggleFast]
- ok   every bound command is documented
- ok   the help row names the bound key [/]
- ok   the menu row shows escape [Esc]

## Quality of life (skip, hop, toasts) - PASS (43 ok, 0 bad)

- ok   hold enters skip [SkipUnseen/True]
- ok   hold walks off the current line [act1.testovaya-stsena.intro.n001]
- ok   skip stops on a screen the player owns [ScreenText act1.testovaya-stsena.intro.st001]
- ok   release returns the previous mode [Fast]
- ok   modal swallows the skip press [Manual]
- ok   and the release leaves nothing stuck [Manual/False]
- ok   read-only skip stays on new content [1 seen, pending False]
- ok   hop stops on a menu or a title card [ScreenText act1.testovaya-stsena.intro.st001]
- ok   a second hop walks on from a title card [Menu act1.testovaya-stsena.intro.m001]
- ok   a pending choice is not walked through [act1.testovaya-stsena.intro.m001]
- ok   the menu can still be answered after a hop [act1.testovaya-stsena.sdelayte-vid-chto-nichego-ne-bylo.d001]
- ok   stepping reaches the same node as the hop [act1.testovaya-stsena.intro.st001 vs act1.testovaya-stsena.intro.st001]
- ok   one hop walked the act to its end [act1.pryzhkovaya-stsena.intro.n001]
- ok   stepping does reach the end too [guard 4]
- ok   a hop writes one save, not one per branch head [1]
- ok   stepping over the same ground writes more [3 vs 1]
- ok   chip auto toggles the mode [Auto]
- ok   chip skip latches [SkipUnseen]
- ok   chip skip releases [Manual]
- ok   the view saw every mode change [5]
- ok   quicksave reports success [ui.toast.saved]
- ok   a failed quicksave says so [ui.toast.saved, ui.toast.save_failed]
- ok   loading an empty slot says so [ui.toast.saved, ui.toast.save_failed, ui.toast.load_failed]
- ok   quickload restores the position [act1.testovaya-stsena.intro.n001 was act1.testovaya-stsena.intro.d001]
- ok   quickload reports success [ui.toast.saved, ui.toast.save_failed, ui.toast.load_failed, ui.toast.saved, ... (5 total)]
- ok   text scale clamps to the readable band [0.8 / 1.15]
- ok   key hints are on by default [off means a new player sees no bindings]
- ok   skip crosses unread lines by default [off is the read-only mode the player can choose]
- ok   default text scale is neutral [1]
- ok   the scan found the interface calls [177]
- ok   no code asks for an undocumented key
- ok   the act opens in the first language [Ru]
- ok   the line on screen follows the language [act1.testovaya-stsena.intro.n001 en after 1 updates]
- ok   it was swapped in place, not re-rendered [0 extra renders]
- ok   the last remembered line changed [act1.testovaya-stsena.intro.n001 ru -> act1.testovaya-stsena.intro.n001 en]
- ok   no remembered line stayed in the old language [0 of 1]
- ok   the line is still being revealed [typing True]
- ok   the switch finishes it instead of mixing languages [0 in-place updates, typing False]
- ok   leaving the session hands the pace back to manual [Manual/False/Manual]
- ok   and drops the hop that was in flight [typing False]
- ok   the walk reached a question [4 steps]
- ok   a panel stops the mouse path as well as the keys [act1.testovaya-stsena.intro.m001]
- ok   and lifting it answers the question [same node]

## Totals

- passed: 493
- failed: 3
