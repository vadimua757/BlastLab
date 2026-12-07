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
| BlastLab.Core | Domain, Application, Presentation, Simulation, Infrastructure (composition root: GameBootstrapper, SandboxBootstrapper, SceneLoader, AppSettings, SavePaths, PreferencesApplier) |
| BlastLab.Editor (Editor) | Domain, Simulation, Presentation, UnityEngine.UI (PlayFromMainMenu; UiKit* — меню BlastLab ▸ UI; FractureGenerator — меню BlastLab ▸ Generate Fracture Sets) |
| BlastLab.Tests (Editor) | усі модулі |
| BlastLab.Tests.PlayMode | Core, Application, Domain, Presentation, Simulation, Infrastructure, UnityEngine.UI, Unity.InputSystem |


## Запуск
Відкрити папку проєкту в Unity Hub → сцена `Assets/_BlastLab/Scenes/MainMenu.unity`.

## Керування камерою (Sandbox)
| Дія | Телефон | Editor (миша) |
|---|---|---|
| Обертати | 1 палець | ліва кнопка |
| Переміщати | 2 пальці | права або середня кнопка |
| Масштаб | щипок | колесо |

Жест, що почався над UI, камера ігнорує. Палець належить будівництву, а не камері, коли він затиснув розміщений блок (до спрацювання long-press або, на невиділеному блоці, до руху понад slop — тоді жест віддається камері), тягне предмет із каталогу чи блок, і до відпускання всіх пальців після drop. Під час drag камера не обертається, не панорамує й не масштабується; другий палець не пан/zoom, а поворот предмета. Те саме для миші в Editor. Авто-пан біля краю екрана під час drag не робиться (v1).

Межі, швидкості та інерція налаштовуються в `Assets/_BlastLab/ScriptableObjects/CameraSettings.asset`.

## Будівництво (Sandbox)
- **Перетягування з каталогу (drag & drop):** потягнути кнопку предмета **вгору** (або затиснути її ~0,3 с і тягнути в будь-який бік) — предмет «виходить» з панелі; прев'ю йде за пальцем трохи вище нього (щоб палець його не закривав), прив'язане до сітки: зелене = можна, червоне = ні. Відпустити над полем — предмет ставиться (один крок Undo); відпустити над панеллю — скасування без змін. Горизонтальний свайп по каталогу лише гортає його.
- **Перенесення блока:** затиснути розміщений блок ~0,25 с (вже виділений блок — просто тягнути) → прев'ю → відпустити: блок переноситься (одна команда Move = один крок Undo, не на кожен кадр). Невалідна клітинка → блок лишається на місці, підказка пояснює причину. Рух пальця по невиділеному блоку до спрацювання long-press — це обертання камери.
- **Смітник:** під час перенесення блока справа з'являється зона з іконкою кошика (підсвічується червоним під пальцем); відпустити на ній — **Delete** (Undo повертає блок).
- **Поворот під час drag:** тап другим пальцем по полю, кнопка **Rotate** або права кнопка миші в Editor.
- **Copy (Дублювати):** кнопка ставить копію виділеного об'єкта на найближче вільне місце поруч (праворуч, ліворуч, спереду, ззаду, зверху, далі кільцями) і виділяє копію; один крок Undo; ліміти об'єктів і зарядів діють; «No free spot nearby», якщо місця немає.
- **Тап-схема лишається запасною:** вибрати об'єкт у панелі знизу → тап по землі або по блоку ставить його (поки палець притиснутий — прев'ю). Повторний тап по кнопці в панелі скасовує вибір.
- Без вибраного об'єкта: тап по блоку виділяє його; тап по вільній землі переносить виділений блок.
- Кнопки праворуч: **Rotate** (наступний об'єкт або виділений блок на 90°), **Copy**, **Delete**, **Undo** / **Redo**, **Launch** / **Build** (у режимі Launch редагування й drag заблоковані).
- Сітка, ліміти й пороги drag (long-press, slop, кут «вгору» для каталогу, відступ прев'ю над пальцем, миттєвий drag виділеного блока) — `ScriptableObjects/PlacementSettings.asset`, каталог — `ScriptableObjects/Catalog/ObjectCatalog.asset`.

**Каталог** (розмір у клітинках по 0,5 м; міцність — абстрактний рівень 1–5):

| Предмет | id | Розмір | Міцність | Модель |
|---|---|---|---|---|
| Wooden Barrel | block_cube | 2×2×2 | 2 Light | Poly Haven `wine_barrel_01` |
| Wooden Crate | block_brick | 2×1×1 | 3 Medium | Poly Haven `wooden_crate_02` |
| Timber Beam | block_beam | 6×1×1 | 3 Medium | процедурна, текстура Wood092 |
| Pallet Stack | block_plank | 4×1×2 | 1 Fragile | процедурна (3 піддони) |
| Concrete Column | block_pillar | 1×4×1 | 4 Sturdy | процедурна, Concrete034 |
| Cement Bags | block_slab | 4×1×4 | 2 Light | піддон + 24 мішки Poly Haven `cement_bag` |
| Steel Safe | block_heavy | 2×2×2 | 5 Reinforced | процедурна |
| Metal Drum (проп) | prop_barrel | 1×2×1 | 1 Fragile | Poly Haven `Barrel_01` |
| Cardboard Box (проп) | prop_cardboard_box | 1×1×1 | 1 Fragile | Poly Haven `cardboard_box_01` |
| Dynamite … Explosive Barrel | charge_* | див. нижче | — | процедурні; Explosive Barrel — Poly Haven `Barrel_01` (explosive) |

## Руйнування (режим Launch)
- Блоки стоять нерухомо, доки їх не зачепить удар або вони не втратять опору; тоді фізика отримує їх і всі дотичні блоки.
- Кожен блок має абстрактну ігрову «цілісність» за рівнем міцності 1–5; на нулі розпадається на уламки з пулу.
- **Заряди:** тап по заряду в режимі Launch підриває його. У каталозі п'ять зарядів, знайомих з ігор (вигляд і назва — лише візуальні): **Dynamite** (Lv 1), **Dynamite Bundle** (Lv 2), **Gas Canister** (Lv 3), **TNT Crate** (Lv 4), **Explosive Barrel** (Lv 5). Сила — абстрактний ігровий рівень 1–5 з `ScriptableObjects/BlastSettings.asset` (досяжність в ігрових одиницях, шкода цілісності й поштовх зі спадом за кривою), не реальні характеристики речовин. Заряди в досяжності іншого спрацьовують із затримкою (ланцюгова реакція).
- Іконки каталогу — `Art/Icons`, відрендерені з префабів.
- **Лише в Editor і development-збірці:** тап по блоку в режимі Launch ламає його напряму (для тестування).
- Повернення в **Build** відновлює всі об'єкти з layout і прибирає уламки.
- У режимі Launch замість інструментів будівництва: **Reset** — той самий запуск ще раз (усе стає як було розставлено, без виходу в Build), **Slow** — сповільнення 0,25× (крок фізики теж зменшується, тож рух плавний), **Pause** — пауза (камеру можна крутити). Повернення в Build або вихід з Sandbox завжди повертає нормальну швидкість.
- Налаштування — `ScriptableObjects/DestructionSettings.asset` (ігрові значення, не фізичні властивості матеріалів).
- **Як ламаються предмети (TASK 006B):** кожен предмет має заздалегідь згенерований набір уламків (`ScriptableObjects/Fracture`) — брус розколюється на довгі тріски вздовж волокон, бетонна колона на брили (з «нутром» на зламі), ящик і піддони на дошки, бочка на клепки, обручі й дно, коробка на панелі, мішки цементу розлітаються, сейф втрачає дверцята, металева бочка лишається цілою. Після зміни префаба запустіть **BlastLab ▸ Generate Fracture Sets**.
- Матеріал предмета (`MaterialKindSettings.asset`: дерево, бетон, метал, картон, сипке) задає тертя й пружність уламків, ігрову щільність (масу), колір пилу й дрібних уламків та звук руйнування (синтезований). Уламки лежать 20 с (пул 300).

## Прогрес
Див. `AGENTS.md` (правила роботи) і git log.

## Тести
Unity: Window ▸ General ▸ Test Runner ▸ EditMode / PlayMode ▸ Run All.
CLI: `Unity.exe -batchmode -nographics -projectPath <path> -runTests -testPlatform EditMode -testResults results.xml` (потрібна активована ліцензія).

## Збірка Android
File ▸ Build Profiles ▸ Android ▸ Switch Platform ▸ Build. Application ID: `com.blastlab.sandbox`, орієнтація — лише landscape, IL2CPP/ARM64. Збірка потребує JDK/SDK/NDK з Unity Hub (Android Build Support).

- **BlastLab ▸ Build ▸ Android Development APK** — dev-збірка з профайлером і оверлеєм FPS (`Builds/Android/blastlab-dev.apk`).
- **BlastLab ▸ Build ▸ Android Release AAB** — підписаний AAB для Google Play (`Builds/Android/blastlab.aab`). Підпис береться лише зі змінних середовища `BLASTLAB_KEYSTORE`, `BLASTLAB_KEYSTORE_PASS`, `BLASTLAB_KEY_ALIAS`, `BLASTLAB_KEY_PASS`; необовʼязково `BLASTLAB_VERSION_CODE`, `BLASTLAB_BUILD_OUT`. CLI: `Unity.exe -batchmode -quit -projectPath <path> -buildTarget Android -executeMethod BlastLab.Editor.BuildCommands.AndroidRelease`.
- Keystore і паролі зберігаються **поза репозиторієм** (`%USERPROFILE%.blastlab`). Зробіть резервну копію цієї папки: без keystore не можна оновити застосунок у Google Play.
- Після release-збірки Unity записує в `ProjectSettings.asset` рядок `AndroidKeystoreName: '{inproject}: '` — не комітити його.
- `vulkanEnablePreTransform` має бути вимкнено: з ним на Mali (Samsung Tab S10 Lite) при render scale 1.0 частина екрана не оновлювалась.

## CI (GitHub Actions)
`.github/workflows/ci.yml` (game-ci): EditMode-тести і dev-APK на кожен push/PR; підписаний AAB — на тег `v*` або вручну, якщо задано секрет keystore. Секрети репозиторію: `UNITY_EMAIL`, `UNITY_PASSWORD`, `UNITY_LICENSE`, `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASS`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASS`.

## Продуктивність і якість (TASK 011)
- Рівні якості: **Low** (без пост-обробки, render scale 0.7, без HDR, тіні 512 / 25 м), **Medium** (render scale 0.8, жорсткі тіні), **High** (render scale 1.0, мʼякі тіні 2048, 2 каскади), **PC** (deferred + SSAO, лише ПК). За замовчуванням: Android — Medium, ПК — PC.
- **Auto** (за замовчуванням): на телефоні, якщо FPS два вікна по 4 с поспіль нижче 0.85 × цільового (60), рівень знижується на один і запамʼятовується для пристрою (`detectedQuality`). Вгору сам не піднімається — High обирається вручну. Логіка — `AutoQualityPolicy` / `QualityLevels` (Application), застосування — `AutoQualityController` (Core).
- Dev-збірка: угорі FPS / мс / кількість уламків і кнопка **Bench** — фіксована важка сцена (`BenchmarkScenario`, 98 обʼєктів, 5 зарядів), 10 с вимірювання на кожному рівні якості. Рядки `BENCH ...` у `adb logcat -s Unity` (avg / 1% low FPS, CPU / GPU мс, GC).
- Samsung Tab S10 Lite (Mali-G68): Low 60 / 59, Medium 60 / 59, High 54 / 30 fps (avg / 1% low). Обмеження — GPU (головне — bloom); CPU ~9 мс, GC під час гри майже нуль.

## Графіка
- Реалістичний стиль: PBR-матеріали URP Lit з CC0-текстурами ambientCG (1K, ASTC 6×6 на Android). Джерела й ліцензія — `Assets/_BlastLab/Art/Textures/CREDITS.md`.
- Матеріали — `Art/Materials/Palette` (за рівнем міцності) і `Art/Materials/Floor.mat`; меші блоків і уламків — `Art/Meshes`.
- Пост-обробка — `Settings/SampleSceneProfile.asset` (ACES, bloom, віньєтка, корекція кольору).

## UI kit
- Тема — `Assets/_BlastLab/ScriptableObjects/UI/UiTheme.asset` (палітра за ролями `UiColorRole`, розміри шрифтів, радіуси, мінімальний розмір дотику, тривалість переходів). Компоненти `Themed*` (Button, Text, Panel, Image) і `ScreenTransition` беруть вигляд лише з теми; кольори в компонентах не серіалізуються.
- Спрайти (панель, кнопка, коло, градієнт, іконки) генеруються процедурно в `Assets/_BlastLab/Art/UI/UiKit.png`: **BlastLab ▸ UI ▸ Generate UI Kit**. Змінюючи форми (`UiKitIconShapes`, `UiKitSpriteGenerator`), збільште `UiKitSpriteGenerator.Version` — інакше аркуш вважається актуальним і не перегенерується (тест `UiKitGeneratorTests` перевіряє, що аркуш актуальний).
- **BlastLab ▸ UI ▸ Apply UI Kit to Scenes** — застосовує кіт до MainMenu, Sandbox і префаба CatalogButton та підключає поля View (зокрема створює кнопку **Copy** після Rotate і зону `TrashZone` для drag & drop, якщо їх ще немає). Ідемпотентний: повторний запуск нічого не змінює. CLI: `-executeMethod BlastLab.Editor.UiKitSceneStyler.Apply`.
- Змінити палітру: відредагувати `UiTheme.asset` в Inspector — відкриті сцени оновлюються одразу (і позначаються зміненими, щоб їх зберегти). Сцени, які не були відкриті, перезапустіть через **Apply UI Kit to Scenes**.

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

## Як додати новий об'єкт (без коду)
1. Покладіть модель (FBX або префаб) у `Assets/_BlastLab/Art/Models/<назва>/`. Якщо в моделі власні текстури — створіть для неї матеріал URP Lit (або вкажіть матеріал у вікні нижче). CC0-джерела додайте в `Art/Textures/CREDITS.md`.
2. Меню **BlastLab ▸ New Object…**:
   - **Model** — перетягніть модель; розмір у клітинках (0,5 м) і назва підставляться самі (кнопка **Suggest** — заново).
   - **Id** — стабільний ідентифікатор (`block_…`, `prop_…`, `charge_…`; малі латинські літери, цифри, `_`). Після релізу не змінювати: він зберігається в сценах.
   - **Category** — Block / Prop / Charge. Для Charge — **Power level** 1–5 (абстрактний ігровий рівень).
   - **Durability** (1–5), **Material** (дерево, бетон, метал, картон, сипке — фізика, пил, звук уламків) і **Break style**:
     *Parts* — модель розлітається на свої частини (одна частина = цілий предмет, як металева бочка);
     *Planks* — ящик на дошки; *Staves* — бочка на клепки; *Panels* — коробка на панелі;
     *Voronoi* — уламки процедурних частин з мешами `Box_*`.
   - **Keep proportions** — вписати без спотворень (вимкнено = розтягнути на весь розмір).
3. **Create** — інструмент сам створить префаб (pivot унизу по центру, колайдер = розмір), конфіг, запис у каталозі (блоки й пропи — перед зарядами), набір уламків та іконку. Об'єкт одразу з'являється в панелі Sandbox.
4. Перевірка: **BlastLab ▸ Validate Catalog** (пише проблеми в Console) і Test Runner ▸ EditMode.

Інші команди меню **BlastLab**: **Generate Fracture Sets** (після зміни префабів), **Rebuild Catalog Icons** (після зміни вигляду).

## Оточення: кар'єр
- Зона будівництва — рівний бетонний майданчик 44 × 44 м (сітка ±20 м), навколо — дно кар'єру зі щебеню (колайдер для уламків), терасовані скельні стіни, валуни, бетонні відбійники з трьох боків майданчика.
- Небо — HDRI (Poly Haven, CC0): воно ж дає відбиття, навколишнє світло й туман; напрямок сонця обчислюється з найяскравішої точки HDRI.
- Усе будує **BlastLab ▸ Build Quarry Environment** (`Scripts/Editor/QuarryEnvironmentBuilder.cs`): параметри (радіус і висота терас, кількість валунів, розмір майданчика) — константи на початку файлу; повторний запуск замінює об'єкт `Environment` у Sandbox.
- Бюджет: кілька тисяч трикутників, без додаткових джерел світла.

## Збереження і налаштування (TASK 010)
- **Sandbox ▸ Saves** (лише в режимі Build): три слоти з мініатюрою, кількістю об'єктів і часом. *Save* перезаписує слот, *Load* замінює сцену (історія Undo очищається), *Delete* очищає слот.
- Файли: `Application.persistentDataPath/saves/slot_N.json` (+ `slot_N.png`), налаштування — `settings.json` там само.
- Запис атомарний: спершу `*.tmp`, потім заміна; попередня версія лишається як `*.bak`. Пошкоджений файл не валить гру: читається `.bak`, а якщо й він непридатний — слот позначено «Damaged».
- Формат має `formatVersion`. Змінюючи формат: збільшити `JsonLayoutRepository.CurrentFormatVersion` і зареєструвати крок у `SaveMigrator` (JSON версії N → N + 1). Файл новішої версії не завантажується й не перезаписується.
- Об'єкти, яких уже немає в каталозі або які не проходять правила розміщення, пропускаються (гравець бачить кількість).
- **Головне меню ▸ Settings:** якість графіки (кнопка перебирає Auto → Low → Medium → High → (PC на ПК) → Auto), гучність, вібрація, чутливість камери (0.5–2). Застосовуються одразу, на диск — при закритті вікна. Формат `settings.json` — версія 2; файл версії 1 (прапорець high quality) читається як Auto.
