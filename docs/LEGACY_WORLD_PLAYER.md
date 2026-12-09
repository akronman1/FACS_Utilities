# Legacy World Player v0.2 (experimental)

## Requirements
- Unity 2022.3; a separate desktop test project is recommended.
- Python 3 for the optional CyanEmu bridge.
- For SDK2 simulation: a legally obtained VRChat SDK2 (tested with 2022.04.20.16.27) and CyanEmu 0.3.10, available from https://github.com/CyanLaser/CyanEmu/releases.
- A local Windows scene AssetBundle / .vrcw that you have permission to use.

## Install from this fork
1. Download or clone this repository. Close Unity and back up your project.
2. Copy the repository's entire com.facs01.utilities directory into the project's Packages directory, replacing the upstream embedded FACS package. Do not install two copies of FACS. The package folder must be Packages/com.facs01.utilities for the installer, even though its package identifier is com.facs01.facs_utilities.
3. For SDK2, install and configure the SDK and CyanEmu in Assets. See the compatibility notes below.
4. From the repository directory, run the following commands (replace the example path):

    py tools/apply_patch.py "E:\UnityProject" --check
    py tools/apply_patch.py "E:\UnityProject"

   The installer validates source anchors and creates a timestamped backup of changed files under FACS_WorldPlay_Backups in the project root. If validation fails, do not force a patch.
5. Open Unity. Ensure both Reload Domain and Reload Scene are enabled, or disable Enter Play Mode Options. In CyanEmu Settings enable CyanEmu and Spawn Player Controller. Leave Replay Buffered Triggers disabled for the initial test.
6. Start with an empty saved scene. Open FACS Load Bundle, select the local world file in Edit Mode, click the entry number to read its scene list, then click Play World. Use Game View for input. Stop Play Mode to return to the editor.

## SDK2 compatibility notes for Unity 2022.3
The historical SDK is no longer supported. These local-only compatibility edits were used for the test; they are not a supported upload configuration.
- If missing UnityEngine.UI / Timeline types, install com.unity.ugui (1.0.0) and com.unity.timeline (1.7.6). For missing Burst or Mathematics dependencies, the versions suggested during setup were 1.8.7 and 1.2.6. Match dependencies to your project; SDK DLL duplicates can cause conflicts.
- In Assets/VRCSDK/Dependencies/VRChat/Editor/EnvConfig.cs, guard PlayerSettings.SetVirtualRealitySDKs with #if !UNITY_2020_1_OR_NEWER; guard the SetGraphicsSettings() call with #if !UNITY_2022_1_OR_NEWER. In the quality-setting dictionaries use globalTextureMipmapLimit instead of textureQuality for Unity 2022.3.
- Configure the original VRChat layers before importing FACS; in particular Pickup must be layer 13. Use the SDK layer setup where possible. If the old SetupCollisionLayerMatrix() fails, configure the matrix manually or copy only the matrix value from a compatible configured project after comparing layer assignments. SDK3 collision settings are not proven identical to SDK2.
- SDK2's old login may reject email verification. Login is not required for local simulation. Do not disable account security to use this fork.

## Architecture
FACSWorldPlayLauncher records bundle and scene paths in SessionState and enters Play Mode. It loads the scene in Single mode, processes PipelineManager as upstream FACS does, and sets FACS.WorldPlay.Ready after load completion. CyanEmu retains its early SDK2 event registration, waits for readiness, discovers the active descriptor in the target scene, disables duplicate EventSystems there, and resumes network-ready simulation and local player creation. The original additive loading mode is retained when already in Play Mode.

## Qualification / known limits
One legacy Windows world was successfully tested on December 9, 2026. Runtime logs confirmed scene activation, one original spawn, local player registration, respawn, station entry/exit, local RPC, object pickup/drop and teleport triggers. The tester confirmed the mirrors, music, lighting and controls worked as expected. This is not a full compatibility suite.
- 35 missing-script warnings remained, alongside 8 audio spatializer failures, 2 convex-mesh warnings and a Potential OverSync warning. Avatar pedestal RPC was observed; actual avatar switching was not confirmed.
- Local scene bundles only; one world per Play Mode session. No live world switching, server emulation, account login or network multiplayer.
- SDK3 ClientSim integration, other world versions, repeated start/stop and a clean install from the repository still require testing.
- This is not an official VRChat client or SDK.

## Credits and licensing
Original FACS Utilities by FACS01: OSL-3.0; see ../LICENSE.md. The fork modifies the loader and adds an editor-only launcher. CyanEmu by CyanLaser and contributors: MIT. The installer patches the user's separate local installation; no CyanEmu or VRChat SDK distribution is bundled. No world files or personal test logs are included.
