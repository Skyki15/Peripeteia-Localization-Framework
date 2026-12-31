LOCALIZATION FRAMEWORK 1.2.1

Shows the texts of Peripeteia in another language. A language is a folder
with text files, so anyone can translate without programming.

It comes with German, French, Italian, Spanish, Polish, Ukrainian, Brazilian
Portuguese, Russian, Japanese, Simplified Chinese and Korean: menus, options,
keys, prompts, save messages, all guns, ammunition and implants with their
descriptions, all diary entries, all notes and computers (but three that
quote real books), and the conversations, remarks, people, things, signs and
screens of all levels.

No native speaker has checked the French, Italian, Spanish, Polish,
Ukrainian, Portuguese, Russian, Japanese, Chinese and Korean texts yet. If
you find a mistake, correct it in the text file and tell me about it.


INSTALL

1. You need BepInEx 6 (bleeding edge be.793, Unity.IL2CPP-win-x64).
2. Put the BepInEx folder of this mod into your Peripeteia folder.
3. Start the game, click the flag at the top right of the main menu and
   choose your language. Until then the game stays English.


CHANGING THE LANGUAGE

The flag on the main menu shows the language in use. Click it to see the
flags of the others, then click one of those. The game switches at once and
remembers it.

There are two other settings in
BepInEx\config\community.peripeteia.localizationframework.cfg

NotesFont: the font for notes in letters the game's typewriter font doesn't
have, like Russian or Ukrainian ones (see below). It is in the Mod
Configurator too.
ListNewTexts: for translators, collects the texts that have no translation
yet (it is on).


CHANGING THE FONTS

Notes: put a font file (.ttf or .otf) into
BepInEx\plugins\LocalizationFramework\Fonts and set NotesFont to its name,
for example Kurland-Regular. The next note you open has it. You don't have to
install the font or restart the game. The name of a font that is installed in
Windows works too, for example Consolas.
The font needs the letters of your language: what it lacks comes from Courier
New.
If you have put another font into the game's own files (with UABE, for
example), set NotesFont to Game, and the mod leaves it alone.

Menus: to change the letters the mod adds, put your own .ttf into
BepInEx\plugins\LocalizationFramework\Fonts in place of
MPLUS1p-Medium.ttf, under the same name.


HOW TO TRANSLATE

1. In BepInEx\plugins\LocalizationFramework\Languages make a folder with
   the name of your language. After a restart it is in the list on the main
   menu.
2. Put a picture of your flag into it and name it flag.png (240 x 160 fits
   best). Without one the menu shows the first two letters of the name.
3. Put a text file into it, name it name.txt and write only the name of your
   language in it, the way its speakers write it. The menu shows that next to
   the flag. Without this file it shows the name of the folder.
4. Put more text files (.txt, saved as UTF-8) into it, as many as you like.
   The German folder shows how it can look.
5. One line for each text:

   English text = translation

   \n is a line break. Lines that start with # are only notes for you.
   Capital letters and extra spaces in the English text don't matter.

6. Things that change go into { }. The word inside is up to you:

   Press {key} to pick up {item} = [{key}] Aufheben: {item}

   The mod also translates what stands in the gap, if it knows it. In the
   translation the gaps can stand in any order. A gap at the start of a
   line holds five words at most.

7. Play with ListNewTexts on. Everything the game shows without a
   translation is added to "_new texts.txt" in your folder. Write the
   translation behind the = and it is used from the next start on.
8. If your language needs a certain font for its notes: put the font file into
   your folder too, and a text file named font.txt with only the name of the
   font in it. Players who choose their own with NotesFont still get that.
9. The signs and screens in the levels have a file of their own, signs.txt.
   Keep those texts short: a screen has room for 8 lines of about 15 letters,
   or of 10 Japanese, Chinese or Korean signs. The first lines of the German
   one say more.
10. To share your translation, give others your folder. They put it into
   their Languages folder.

To see your changes without a restart, switch the language to English and
back.

The labels in the options are narrow: about ten letters fit in a line, or
five Japanese, Chinese or Korean signs. Don't put spaces between Japanese or
Chinese signs: prompts, dialogues and notes break the line there.
Notes may be longer than the English ones: if one doesn't fit on the screen,
its letters get smaller. The diary's list shows only the start of an entry;
the mod takes that from your translation of the whole entry.


GOOD TO KNOW

- Voices, pictures and the babble of the man on TV stay as they are.
- The fonts of the menus only have English letters. The mod adds the others:
  accents, Polish, Russian, Ukrainian, Greek, Japanese, Chinese, Korean. They
  look a little plainer than the game's own.
- The game's typewriter font lacks many letters too. Notes that need them are
  shown in Courier New, the typewriter font of Windows, or in the one that
  the language or you choose (see CHANGING THE FONTS).
- In prompts, dialogues, notes and on the screens in the levels the Japanese
  signs come from Windows, from the font Yu Gothic UI. The Chinese ones come
  from Microsoft YaHei and the Korean ones from Malgun Gothic everywhere.
  Both fonts are part of Windows 10 and 11. If the signs are missing in the
  menus (Linux), put a font file that has them (.ttf or .ttc) into the Fonts
  folder of this mod.
- The language files hold story texts of the whole game: reading them spoils
  it.
- Nothing in the game's own files or in your saves is changed. To remove
  the mod, delete BepInEx\plugins\LocalizationFramework.


LICENSE

The code is under the MIT license. The game's own texts in the language files
belong to the developers of Peripeteia. The added letters come from the font
M PLUS 1p (The M+ Project Authors, SIL Open Font License, see the Fonts
folder).


CHANGELOG

1.0.0 - First release: German, Polish, Ukrainian, Brazilian Portuguese,
Russian, Japanese and Korean.

1.1.0 - French, Italian, Spanish and Simplified Chinese.

1.1.1 - New setting NotesFont: choose the font for Russian, Ukrainian and
other notes the typewriter font lacks letters for, or keep a font you have
put into the game's files yourself.

1.1.2 - Notes can use any font file from the Fonts folder, without
installing it. A language can bring its own font for them.

1.1.3 - Some people still spoke English, like the civilians in the
Outskirts.
- Also translated: locked doors, the attempts left in the hacking game, the
message about a full inventory.
- The arena menu in Ratical no longer cuts off its numbers.

1.2.0 - The signs and screens in the levels are translated too, like those
at the station and in the waterworks of the Outskirts. Translators find them
in signs.txt.
- Names that were still English are translated as well: the club guards,
dumpsters, pieces of broken crates and more.

1.2.1 - Conversations in custom maps (Map Importer) stay in the language
their author wrote them in. Before, single sentences were translated.
