# BlastLab Sandbox

Мобільний 3D sandbox-полігон (Unity 6, URP, Android first). Лише вигадані, абстрактні ігрові сценарії.

## Вимоги
- Unity `6000.6.10f1` (див. `ProjectSettings/ProjectVersion.txt`)
- Android Build Support (IL2CPP, ARM64)

## Структура
```
Assets/_BlastLab/
  Art/ Audio/ Prefabs/ Scenes/ ScriptableObjects/ Settings/
  Scripts/{Core,Domain,Application,Presentation,Simulation,Infrastructure,Editor}
  Scenes: MainMenu (початкова, постійна: bootstrap + UI), Sandbox (підлога, камера, світло; завантажується additive)
  Tests/EditMode, Tests/PlayMode
```

## Assembly Definitions
| Assembly | Залежить від |
|---|---|
| BlastLab.Domain | — (без UnityEngine) |
| BlastLab.Application | Domain |
| BlastLab.Simulation | Domain |
| BlastLab.Presentation | Application, Simulation, Domain, UnityEngine.UI, Unity.InputSystem |
| BlastLab.Infrastructure | Domain, Application |
| BlastLab.Core | Domain, Application, Presentation, Simulation (composition root: GameBootstrapper, SandboxBootstrapper, SceneLoader, AppSettings) |
| BlastLab.Editor (Editor) | — (PlayFromMainMenu: Play з будь-якої сцени стартує з MainMenu) |
| BlastLab.Tests (Editor) | усі модулі |
| BlastLab.Tests.PlayMode | Core, Application, Domain, Presentation, Simulation |


## Запуск
Відкрити папку проєкту в Unity Hub → сцена `Assets/_BlastLab/Scenes/MainMenu.unity`.

## Керування камерою (Sandbox)
| Дія | Телефон | Editor (миша) |
|---|---|---|
| Обертати | 1 палець | ліва кнопка |
| Переміщати | 2 пальці | права або середня кнопка |
| Масштаб | щипок | колесо |

Межі, швидкості та інерція налаштовуються в `Assets/_BlastLab/ScriptableObjects/CameraSettings.asset`.

## Будівництво (Sandbox)
- Вибрати об'єкт у панелі знизу → тап по землі або по блоку ставить його (поки палець притиснутий — прев'ю: зелене = можна, червоне = ні). Повторний тап по кнопці в панелі скасовує вибір.
- Без вибраного об'єкта: тап по блоку виділяє його; тап по вільній землі переносить виділений блок.
- Кнопки праворуч: **Rotate** (наступний об'єкт або виділений блок на 90°), **Delete**, **Undo** / **Redo**, **Launch** / **Build** (у режимі Launch редагування заблоковане).
- Сітка й ліміти — `ScriptableObjects/PlacementSettings.asset`, каталог — `ScriptableObjects/Catalog/ObjectCatalog.asset`.

## Руйнування (режим Launch)
- Блоки стоять нерухомо, доки їх не зачепить удар або вони не втратять опору; тоді фізика отримує їх і всі дотичні блоки.
- Кожен блок має абстрактну ігрову «цілісність» за рівнем міцності 1–5; на нулі розпадається на уламки з пулу.
- **Blast Orb:** тап по заряду в режимі Launch підриває його. Ефект — абстрактний ігровий: рівень сили 1–5 (у конфігу об'єкта), досяжність в ігрових одиницях, шкода цілісності й поштовх зі спадом за кривою. Заряди в досяжності іншого спрацьовують із затримкою (ланцюгова реакція). Налаштування — `ScriptableObjects/BlastSettings.asset`.
- **Лише в Editor і development-збірці:** тап по блоку в режимі Launch ламає його напряму (для тестування).
- Повернення в **Build** відновлює всі об'єкти з layout і прибирає уламки.
- У режимі Launch замість інструментів будівництва: **Reset** — той самий запуск ще раз (усе стає як було розставлено, без виходу в Build), **Slow** — сповільнення 0,25× (крок фізики теж зменшується, тож рух плавний), **Pause** — пауза (камеру можна крутити). Повернення в Build або вихід з Sandbox завжди повертає нормальну швидкість.
- Налаштування — `ScriptableObjects/DestructionSettings.asset` (ігрові значення, не фізичні властивості матеріалів).

## Прогрес
Див. `AGENTS.md` (правила роботи) і git log.

## Тести
Unity: Window ▸ General ▸ Test Runner ▸ EditMode / PlayMode ▸ Run All.
CLI: `Unity.exe -batchmode -nographics -projectPath <path> -runTests -testPlatform EditMode -testResults results.xml` (потрібна активована ліцензія).

## Збірка Android
File ▸ Build Profiles ▸ Android ▸ Switch Platform ▸ Build. Application ID: `com.blastlab.sandbox`, орієнтація — лише landscape, IL2CPP/ARM64. Збірка потребує JDK/SDK/NDK з Unity Hub (Android Build Support).

## Графіка
- Реалістичний стиль: PBR-матеріали URP Lit з CC0-текстурами ambientCG (1K, ASTC 6×6 на Android). Джерела й ліцензія — `Assets/_BlastLab/Art/Textures/CREDITS.md`.
- Матеріали — `Art/Materials/Palette` (за рівнем міцності) і `Art/Materials/Floor.mat`; меші блоків і уламків — `Art/Meshes`.
- Пост-обробка — `Settings/SampleSceneProfile.asset` (ACES, bloom, віньєтка, корекція кольору).

## Ефекти вибуху (TASK 008)
- Частинки (спалах, вогонь, дим, пил, іскри) + короткий спалах світла — префаб `Prefabs/VFX/BlastEffect.prefab`, матеріали й текстури частинок — `Art/VFX` (текстури згенеровані скриптом).
- Звук — 3 варіанти, синтезовані процедурно (без сторонніх аудіо-ассетів), `Audio/Blast_*.wav`.
- Тряска камери (сильніша для вищого рівня й ближчого вибуху) і коротка вібрація на Android (вимикається в налаштуваннях).
- **Бюджети** (стартові, уточнити профілюванням на пристроях):

| Що | Ліміт | Де налаштувати |
|---|---|---|
| Одночасні ефекти вибуху | 6 (далі перевикористовується найстаріший) | `ScriptableObjects/VfxSettings.asset` |
| Частинок на один ефект | до ~140 (1+24+30+30+40 max) | префаб `BlastEffect` |
| Одночасні звуки | 6 | `ScriptableObjects/SoundSettings.asset` |
| Уламки | 240 | `ScriptableObjects/DestructionSettings.asset` |

- Усі пули створюються на старті сцени (`BoundedPool<T>` в Application), тож вибухи не створюють об'єктів.
- Unity-модуль **Particle System** (вбудований, `com.unity.modules.particlesystem`) увімкнено в `Packages/manifest.json`.
