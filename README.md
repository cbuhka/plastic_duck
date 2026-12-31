# DuckPilot

Take the wheel of a rubber duck! 🦆

Offline single-player mod for **Placid Plastic Duck Simulator**. Press **F1** in a pool and the duck is yours: swim, turbo, jump, dive, fly.
Made for the Windows IL2CPP build (Unity 2022.3.50) and tested on the first map and the skyscraper rooftop. The in-game panel is in Russian.

[English](#english) · [Русский](#русский)

## English

**Keys** (while you have the wheel)

| Key | Action |
|---|---|
| F1 | Take or release the wheel |
| WASD / arrows | Swim, relative to the camera |
| Shift | Turbo |
| Space | Jump, press again in the air to flap |
| Ctrl or C | Hold to dive, release to leap out of the water |
| Ctrl + Space | Rocket: a much stronger leap from the deep |
| R | Return the duck to the water |
| Q | Quack |
| H | Holy war: every duck in the pool swims at yours |
| + / - | Speed |
| F2 | Turn the beak if the duck swims sideways |

**Good to know**

- The pool floor does not stop a dive: the duck finds it and passes through. The deeper the dive, the higher the leap.
- A fast duck leaves a wake on the water.
- Records for height, distance, time and depth are kept separately for each map.
- A duck that reaches the edge of the map or falls from a great height returns to the pool.
- The mod switches itself off in multiplayer.

**The Swift maneuver:** Space three times, Shift+W, then Ctrl.

**Records to beat** (first map): 18.6 m up, 771.2 m far, 91.8 s in the air, 58.3 m deep.

**Install**

1. Download **BepInEx 6 Bleeding Edge**, the file `BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794` or newer, from [builds.bepinex.dev](https://builds.bepinex.dev/projects/bepinex_be).
2. Unpack it into the game folder. `winhttp.dll` must be next to `Placid Plastic Duck Simulator.exe`.
3. Copy `BepInEx/plugins/DuckPilot.dll` from this repository to the same path in the game folder.
4. Start the game. The first start is slow and needs an internet connection.
5. Enter a pool and press **F1**.

To remove the mod, delete `BepInEx\plugins\DuckPilot.dll`. Settings are in `BepInEx\config\duckpilot.cfg`.
The game's own files are not modified. The source code is in [`src`](src/DuckPilot.cs).

## Русский

Руль для резиновой утки! Нажмите **F1** в бассейне, и утка ваша.

**Клавиши** (пока руль у вас)

| Клавиша | Что делает |
|---|---|
| F1 | Взять или отпустить руль |
| WASD / стрелки | Плыть, направление от камеры |
| Shift | Турбо |
| Space | Прыжок, в воздухе ещё раз – взмах |
| Ctrl или C | Держать – нырнуть, отпустить – вылететь из воды |
| Ctrl + Space | Ракета: вылет из глубины намного сильнее |
| R | Вернуть утку в воду |
| Q | Кря |
| H | Холивар: все утки плывут на вашу |
| + / - | Скорость |
| F2 | Повернуть клюв, если утка плывёт боком |

**Хорошо знать**

- Дно не помеха: утка находит его и проходит насквозь. Чем глубже нырнула, тем выше вылетит.
- За быстрой уткой остаётся след на воде.
- Рекорды высоты, дальности, времени и глубины у каждой карты свои.
- Утка, доплывшая до края карты или упавшая с большой высоты, возвращается в бассейн.
- В сетевой игре мод сам отключается.

**Фигура «Стриж»:** Space три раза, Shift+W, потом Ctrl.

**Рекорды, которые надо побить** (первая карта): вверх 18,6 м, вдаль 771,2 м, в воздухе 91,8 с, глубина 58,3 м.

**Установка**

1. Скачайте **BepInEx 6 Bleeding Edge**, файл `BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794` или новее, с [builds.bepinex.dev](https://builds.bepinex.dev/projects/bepinex_be).
2. Распакуйте в папку игры. `winhttp.dll` должен лежать рядом с `Placid Plastic Duck Simulator.exe`.
3. Скопируйте `BepInEx/plugins/DuckPilot.dll` из этого репозитория по такому же пути в папку игры.
4. Запустите игру. Первый запуск долгий, нужен интернет.
5. Зайдите в бассейн и нажмите **F1**.

Убрать мод: удалите `BepInEx\plugins\DuckPilot.dll`. Настройки лежат в `BepInEx\config\duckpilot.cfg`.
Файлы самой игры не меняются. Исходный код в папке [`src`](src/DuckPilot.cs).

---

Unofficial fan-made mod, not affiliated with the game's developer. No game files are included.
License: [MIT](LICENSE)
