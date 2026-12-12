# Legendary Legend of Legendary Armors

A [Blish HUD](https://blishhud.com) module for Guild Wars 2 that tracks and guides your way to a legendary armor set, light, medium or heavy:

- **Obsidian** (open world)
- **Perfected Envoy** (raids)
- **Ardent Glorious** (PvP)
- **Triumphant Hero's** (WvW)

Pick the set and weight in Settings. Each set keeps its own progress, colours and guides.

Formerly **Obsidian Armor Tracker**: it updates in place, keeps your settings and imports your Obsidian progress on first start.

## Screenshots

| Today | Timegate Plan | Materials |
|---|---|---|
| ![Today](docs/screenshots/today.jpg) | ![Timegate Plan](docs/screenshots/timegates.jpg) | ![Materials](docs/screenshots/materials.jpg) |

| Pieces | History | Guides |
|---|---|---|
| ![Pieces](docs/screenshots/pieces.jpg) | ![History](docs/screenshots/history.jpg) | ![Guides](docs/screenshots/guides.jpg) |

| Craft & Forge, with the Step by step window |
|---|
| ![Craft & Forge](docs/screenshots/craftforge.jpg) |

## Tabs

- **Today**: daily and weekly tasks with countdowns, waypoints and Done ticks that clear at reset, and Untrack to set a task aside until you track it again.
- **Timegate Plan**: your finish date at the current pace, days left per time-gated material, and the unlocks you need.
- **Materials**: have / need for every material, trading post prices and the gold still needed.
- **Craft & Forge**: the recipe tree per piece, and a step-by-step buy, craft and forge list with the cheapest route.
- **Pieces**: the six pieces and what each still lacks; farm one piece first or leave one out.
- **Map Gifts** (Obsidian only): gifts per map, spare currency and the next step.
- **History**: daily progress and farm sessions with gold per hour.
- **Guides**: short guides per set with annotated maps, charts, vendor lists, waypoints and links to the full guides.
- **Settings**: set, weight, colours, HUD strip, map banner and reminders.

## Install

Needs Blish HUD 1.3.0 or later and a Guild Wars 2 API key added in Blish HUD.

- **In Blish HUD**: Settings > Modules > Module Repo, find the module, Install.
- **By hand**: download the `.bhm` file from [Releases](https://github.com/Arkhett/LLLA-Legendary-Legend-of-Legendary-Armors/releases), put it in `Documents\Guild Wars 2\addons\blishhud\modules` and restart Blish HUD.

Enable the module, allow its API permissions and open it from its corner icon. It updates every 5 minutes while open, or when you press Update.

## API permissions

All read-only. Blish HUD gives the module a limited subtoken, never your key, and nothing is sent anywhere except the official GW2 API.

| Permission | Used for |
|---|---|
| account | map chests, masteries, legendary armory |
| inventories | bank, material storage and shared slots |
| characters | character bags, crafting levels |
| progression | achievements and masteries the armor needs |
| unlocks | which armor pieces are done |
| wallet | currencies the recipes use |
| pvp (optional) | Ardent Glorious: ranked league progress |

Progress is saved in `Documents\Guild Wars 2\addons\blishhud\llla`.

## Build

```
dotnet build ObsidianTracker -c Release
```

Needs the .NET SDK 8 or later. Writes `ObsidianTracker.bhm` to `ObsidianTracker\bin\Release\net48\`. (The module folder keeps its old name, `ObsidianTracker`, because LLLA continues the Obsidian Armor Tracker module.)

## Credits

Data checked against the [Guild Wars 2 Wiki](https://wiki.guildwars2.com) (text under GNU FDL 1.3). The Guides tab summarises and links these guides in its own words, with nothing copied: [GuildJen](https://guildjen.com), [Snow Crows](https://snowcrows.com), [Hardstuck](https://hardstuck.gg), [MetaBattle](https://metabattle.com), [RTI guides](https://rtiguides.github.io), [Fast Farming Community](https://fast.farming-community.eu), [GW2 Lunchbox](https://www.gw2lunchbox.com), [PEU Research Center](https://peuresearchcenter.com) and [gw2efficiency](https://gw2efficiency.com).

Maps use official Guild Wars 2 tiles with our own markers; diagrams are our own; item icons come from the official API.

## License

Code under the [MIT License](LICENSE). Game content (map tiles, icons, names) belongs to ArenaNet and is used under the [ArenaNet Content Terms of Use](https://www.arena.net/en/legal/content-terms-of-use), non-commercially.

© ArenaNet LLC. All rights reserved. NCSOFT, ArenaNet, Guild Wars, Guild Wars 2, GW2, Heart of Thorns, Path of Fire, End of Dragons, Secrets of the Obscure, Janthir Wilds, Visions of Eternity, and all associated logos, designs, and composite marks are trademarks or registered trademarks of NCSOFT Corporation. All other trademarks are the property of their respective owners. This is an unofficial fan module, not affiliated with or endorsed by ArenaNet or NCSOFT.
