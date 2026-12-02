# FalconHunter

A Valheim mod: tameable falcons that follow you, circle overhead, land on your raised arm and hunt for you.

The player-facing description, features and settings are in [FalconHunter/Package/README.md](FalconHunter/Package/README.md), which is also the Thunderstore page.

## Requirements

  * [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/)
  * [Jötunn](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/)

## Building

1. Clone with the shared code: `git clone --recurse-submodules <repository url>` (or run `git submodule update --init` in an existing clone).
2. Create `Environment.props` next to `FalconHunter.sln` with your Valheim folder:

   ```xml
   <?xml version="1.0" encoding="utf-8"?>
   <Project ToolsVersion="Current" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
     <PropertyGroup>
       <VALHEIM_INSTALL>C:\Program Files (x86)\Steam\steamapps\common\Valheim</VALHEIM_INSTALL>
       <MOD_DEPLOYPATH>$(VALHEIM_INSTALL)\BepInEx\plugins</MOD_DEPLOYPATH>
       <MOD_CONFIGPATH>$(VALHEIM_INSTALL)\BepInEx\config</MOD_CONFIGPATH>
     </PropertyGroup>
   </Project>
   ```

3. Build `FalconHunter.sln` in Visual Studio, or with `msbuild FalconHunter.sln -restore -p:Configuration=Release`.

A build copies `FalconHunter.dll` to `BepInEx\plugins\FalconHunter` and the translations to `BepInEx\config\FalconHunter\Translations`. A Release build also updates the version in `Package\manifest.json`, regenerates `Nexus\README.txt` from `Package\README.md`, and zips a Thunderstore package into `FalconHunter\ThunderStore`.
