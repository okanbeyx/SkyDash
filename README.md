# SkyDash

![Unity](https://img.shields.io/badge/Unity-6-black?logo=unity)
![CSharp](https://img.shields.io/badge/C%23-Programming-512BD4)
![Platform](https://img.shields.io/badge/Platform-Windows-blue)
![Version](https://img.shields.io/badge/Version-1.0.0-green)
![Multiplayer](https://img.shields.io/badge/Multiplayer-2--8_Players-orange)

## About

SkyDash is a 2D arcade survival game developed using Unity and C#.
Players control a bird, avoid dynamically generated obstacles,
and compete for the highest score.

The game features offline singleplayer and online multiplayer
through private rooms.

## Download

[Download SkyDash for Windows](https://github.com/okanbeyx/SkyDash/releases/tag/v1.0.0)

1. Download the Windows ZIP file.
2. Extract all files.
3. Run SkyDash.exe.

Unity installation is not required.

## Features

- Offline singleplayer
- Online multiplayer for up to 8 players
- Private rooms with join codes
- Player ready system
- Network synchronization
- Dynamic obstacle generation
- Progressive difficulty
- Live leaderboard and match results
- Player names and custom colors
- Pause menu
- Turkish and English localization
- Persistent settings
- Independent music, UI and gameplay volume controls
- Fullscreen and windowed display modes

## Technologies

- Unity 6
- C#
- Universal Render Pipeline (URP)
- Netcode for GameObjects
- Unity Gaming Services
- Unity Relay
- TextMeshPro
- Unity Input System

## Architecture

The source code is organized into four main modules:

| Module | Responsibility |
| --- | --- |
| Gameplay | Bird physics, obstacles, scoring and offline gameplay |
| Online | Multiplayer sessions, synchronization and match management |
| UI | Menus, audio settings and localization |
| Editor | Development and font generation tools |

## Controls

| Key | Action |
| --- | --- |
| Space | Fly |
| ESC | Pause in singleplayer |

## Repository Scope

This repository contains the project's C# source code for
portfolio and technical review purposes.

Third-party assets, complete Unity project files and generated
build files are excluded from the source repository.
The repository is not a standalone buildable Unity project.

Playable Windows builds are available under GitHub Releases.

Version 1.0.0 is a pre-release. Extended multiplayer testing
on separate computers is pending.

## Credits

- Developer: Okan Celikcan
- Menu Music: Daybreak Soda by mumusi
- Font: Jersey 10

