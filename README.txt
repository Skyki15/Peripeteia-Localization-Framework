LOCALIZATION FRAMEWORK 1.0.0

Shows the texts of Peripeteia in another language. A language is a folder
with text files, so anyone can translate without programming.

It comes with a German sample: menus, options, keys, prompts, save messages,
item names, implants, all diary entries, all notes and computers (but three
that quote real books), the people and things of the first level, and the
first conversation of a new game (with the man at the bar). Everything else
is still English.


INSTALL

1. You need BepInEx 6 (bleeding edge be.793, Unity.IL2CPP-win-x64).
2. Put the BepInEx folder of this mod into your Peripeteia folder.
3. Start the game and choose the language in the settings (see below).
   Until then the game stays English.


SETTINGS

In the Mod Configurator, or in
BepInEx\config\community.peripeteia.localizationframework.cfg

Language       The language to show, for example German.
               English = the game as it is.
ListNewTexts   For translators: collects texts that have no translation yet.


HOW TO TRANSLATE

1. In BepInEx\plugins\LocalizationFramework\Languages make a folder with
   the name of your language. That name shows up in the settings after a
   restart.
2. Put text files (.txt, saved as UTF-8) into it, as many as you like. The
   German folder shows how it can look.
3. One line for each text:

   English text = translation

   \n is a line break. Lines that start with # are only notes for you.
   Capital letters and extra spaces in the English text don't matter.

4. Things that change go into { }. The word inside is up to you:

   Press {key} to pick up {item} = [{key}] Aufheben: {item}

   The mod also translates what stands in the gap, if it knows it. In the
   translation the gaps can stand in any order. A gap at the start of a
   line holds five words at most.

5. Play with ListNewTexts on. Everything the game shows without a
   translation is added to "_new texts.txt" in your folder. Write the
   translation behind the = and it is used from the next start on.
6. To share your translation, give others your folder. They put it into
   their Languages folder.

To see your changes without a restart, switch the language to English and
back.

The labels in the options are narrow: about ten letters fit in a line.
Notes may be longer than the English ones: if one doesn't fit on the screen,
its letters get smaller. The diary's list shows only the start of an entry;
the mod takes that from your translation of the whole entry.


GOOD TO KNOW

- Voices, pictures and the random chatter of people stay as they are.
- The fonts of the menus only have English letters. Letters with two dots
  are added by the mod. Other accents are left out in the menus for now.
- The language files hold story texts of the whole game: reading them spoils
  it.
- Nothing in the game's own files or in your saves is changed. To remove
  the mod, delete BepInEx\plugins\LocalizationFramework.


LICENSE

The code is under the MIT license. The game's own texts in the language files
belong to the developers of Peripeteia.


CHANGELOG

1.0.0  First release.
