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
| BlastLab.Editor (Editor) | Domain, Simulation, Presentation, UnityEngine.UI (PlayFromMainMenu; UiKit* — меню BlastLab ▸ UI; FractureGenerator — меню BlastLab ▸ Generate Fracture Sets; YardPropsBuilder + LowPolyMesh — BlastLab ▸ Build Yard Props; GlassAssetsBuilder — BlastLab ▸ Build Glass Assets; Challenge* — меню BlastLab ▸ Challenges і Validate Challenges) |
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

**Вкладки каталогу** над панеллю: **Усе / Блоки / Двір / Заряди** — показують лише предмети своєї групи, порядок і `id` не змінюються. Група — поле `group` конфіга (у вікні New Object… — **Catalog tab**); `Auto` = за категорією: Block → «Блоки», Prop → «Двір», Charge → «Заряди». Тому **Metal Drum** і **Cardboard Box** (пропи) лежать у «Двір», а сарай (Block) потрапляє туди явно (`group = Yard`). У челенджі вкладки сховані, показано «Усе».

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
| Wooden Shed (вкладка «Двір») | block_shed_wood | 8×6×8 | 2 Light | процедурна (Build Yard Props), ~1 940 трикутників, 70 уламків у наборі, 21–22 за руйнування (4 варіанти за стороною удару) |
| Wooden Fence (проп) | prop_fence_wood | 6×3×1 | 1 Fragile | процедурна (Build Yard Props), ~390 трикутників, 20 уламків |
| Mailbox (проп) | prop_mailbox | 1×3×1 | 1 Fragile | процедурна (Build Yard Props), ~160 трикутників, 2 уламки |
| Sedan (проп, «Двір») | prop_car_sedan | 9×3×4 | 3 Medium | модель із Blender (`Tools/Blender/prop_car_sedan.py` → `Art/Models/Yard/Source/*.fbx` + `.parts.json` → Build Yard Props), узагальнений седан без марки, ~3 000 трикутників; багаточастинний: кузов (5 уламків, 2 етапи вм'ятин) + 4 колеса, 2 передні двері, капот, багажник, 4 скла (11 скалок) = 24 уламки |
| Bicycle (проп, «Двір») | prop_bicycle | 4×2×1 | 1 Fragile | процедурна (Build Yard Props), ~1 680 трикутників; багаточастинний: рама (3 уламки) + 2 колеса + кермо = 6 уламків |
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
- **Три рівні уламків (TASK 015, v1 — дерево):** (1) **дошки й частини** — фізичні уламки з пулу (`DebrisPool`, 300); піддони тепер розпадаються на окремі дошки (нижня рама кожного піддона — стрижні й нижні дошки — один уламок, верхній настил — окремі дошки, нижні настили частково попарно; разом 22), брус — на 12 трісок уздовж волокон; (2) **2–4 фізичні скіпки** (`ScriptableObjects/Fracture/Chips_Wood.asset`, 3 форми 0,06–0,15 м, матеріал — самого предмета) при руйнуванні та при сильному ударі без руйнування (шкода ≥ 8 ігрових очок, пауза 0,3 с на предмет, ≤ 8 скіпок на кадр, живуть 5 с, лише з вільних місць пулу понад резерв 24); (3) **тріски-частинки** без фізики й тіней (`SplinterBurstView`, шаблон `Prefabs/VFX/SplinterEmitter.prefab`: меш-частинки з `Art/Meshes/Splinters/Splinter_A|B` — 8 і 12 трикутників, матеріал `Art/Materials/VFX/Splinter_Wood.mat` — URP Particles/Simple Lit, GPU instancing, текстура Wood092 ящика, нових текстур і шейдерів немає): при руйнуванні — сплеск угору й убік із коробки предмета (20 + 30 на м³, ≤ 120), при сильному ударі — конус уздовж нормалі (6–30). **Бюджет:** ≤ 24 уламки на предмет (`DestructionSettings` ▸ «Pieces and chips»), з них 2 — резерв для скіпок у матеріалів зі скіпками (найбільший набір уламків + відірвані частини + 2 ≤ 24); частинки — ≤ 150 живих трісок дерева, ≤ 400 усіх матеріалів, ≤ 150 на сплеск, ≤ 250 нових за кадр (`VfxSettings` ▸ «Splinters»), життя 1,5 с. Інші матеріали поки без трісок і скіпок (015b). Усі ассети трісок і скіпок дерева створює **BlastLab ▸ Build Splinter Assets** (`Scripts/Editor/SplinterAssetsBuilder.cs`, повторюваний), у сцену Sandbox їх під'єднує **BlastLab ▸ Set Up Splinter Bursts**. Лічильник `splinters N` — у dev-оверлеї.
- **Сарай: уламки за стороною удару (TASK 015.2, рішення власника 6):** набір `block_shed_wood_Fracture.asset` має 70 уламків і 4 варіанти (`FractureSet.variants`, сторони −Z фронт із дверима, +Z зад, −X ліво, +X право в просторі сарая). Варіант вибирається за точкою останнього удару заряду; бічне зіткнення (з іншим предметом чи уламком) задає варіант лише доти, доки не влучив перший заряд, а приземлення й удари знизу чи згори варіанта не змінюють ніколи: **ближня стіна** розлітається на окремі дошки (фронт — 14, зад і фронтони — 15), а її прожилини, стовпи, наличники й надверхня частина йдуть разом з однією групою дощок («рама»: на фронті — короткі дошки над дверима, на задній стіні й фронтонах — 3 середні дошки); **дальні стіни** падають цілими панелями (по 1); **двері** — завжди один уламок; **дах** — 2 схили (гребінь — на передньому). Разом 21 (фронт) або 22 уламки — у межах 24 − 2 (резерв скіпок); кожен варіант містить кожну частину сарая рівно один раз, тож маса однакова. Колайдер кожного уламка — одна коробка; щоб дошки ближньої стіни не з'являлися всередині інших уламків, коробка «рами» — лише шар прожилин і стовпів (без дощок), панелі фронтону — без кутових стовпів, двері — їхній зовнішній шар (планки, укіс), панель фронту — до зовнішньої площини дощок (наличники й надверхня планка зовні); деталі поза коробкою можуть занурюватися в землю до ~2,5 см. Ціла модель і трикутники не змінилися (18 панелей 014a). Розкладку без запису ассетів повертає `YardPropsBuilder.DescribeShed()` (`ShedLayout`), її перевіряє EditMode `YardLayoutTests`, у сцені — PlayMode `ShedVariantPlayModeTests`.
- **Предмети двору (TASK 014):** паркан — на штахети, прожилини й стовпи (20), поштова скринька — на стовп і скриньку цілими (2). Їхні уламки — це ті самі дошки й частини моделі, зібрані інструментом **BlastLab ▸ Build Yard Props** (стиль `Prebuilt`; **Generate Fracture Sets** їх не чіпає).
- Матеріал предмета (`MaterialKindSettings.asset`: дерево, бетон, метал, картон, сипке, **скло**) задає тертя й пружність уламків, ігрову щільність (масу), колір пилу й дрібних уламків, звук руйнування (синтезований) і час життя уламків (0 = загальний із `DestructionSettings`). Уламки лежать 20 с (пул 300); тіла пулу використовують `ContinuousSpeculative` (TASK 015.1), щоб тонкі дошки не провалювалися в землю — ціну на CPU перевіряє профілювання на пристрої.
- **Скло** (`MaterialKind.Glass`): легкі слизькі уламки з невеликим відскоком (`Art/Physics/Glass.physicMaterial`), без пилу, лише блискітки, дзвінкий звук `Audio/Break_Glass_*.wav` (синтезований, 3 варіанти) і коротший час життя — 6 с. Матеріал уламків `Art/Materials/Items/Glass_Shard.mat` — стандартний URP Lit, Transparent, без тіней (без нових шейдерів). Усе це створює **BlastLab ▸ Build Glass Assets**. Скляні частини мають багаточастинні предмети (вікна авто).
- **Поступове руйнування багаточастинних предметів (TASK 014b):** предмет із `PartAssembly` на корені префаба й `AssemblyConfig` у записі каталогу (поле `assembly`) має кузов і частини (колеса, двері, капот, скло), кожна з власною абстрактною цілісністю (частка від цілісності рівня міцності). Шкода заряду ділиться за відстанню до кожної частини й кузова (та сама крива спаду, що й для блоків); спершу частини, потім кузов. Кузов проходить етапи «вм'ятин» (підміна меша на заздалегідь підготовлений, без runtime-мешів), етап може відірвати частини; скло розбивається на 3–6 скалок (без тіні, 6 с), інші частини відлітають цілими — усе з пулу уламків. Коли цілісність кузова закінчується, решта частин відлітає й кузов ламається, як звичайний предмет (подія `Broken` одна — челенджі рахують лише кузов). Стан частин живе тільки в Launch: Reset / повернення в Build відновлює предмет; у збереження не потрапляє. **Етапи авто (седан):** заряд Lv1 впритул — кузов отримує першу вм'ятину, скло з боку заряду розбивається, металеві частини лишаються; Lv2 — сильніша вм'ятина, зазвичай ще й скло та двері з боку заряду (кузов цілий); Lv3 впритул — друга вм'ятина, обоє дверей (зриваються на етапі 2), капот, багажник, найближчі колеса й усе скло відлітають, кузов стоїть; Lv5 впритул (або на клітинку далі) — кузов ламається на 5 уламків, решта частин відлітає. Цілісність: кузов 2,5 × 70 = 175, скло 0,2 (14), колеса й двері 0,9 (63 — Lv1 не відриває навіть упритул), капот і багажник 0,8 (56); етапи на 75 % і 40 % цілісності кузова. Велосипед (рама 3 × 20 = 60, колеса й кермо 0,6): Lv1 впритул зриває колеса й кермо, Lv3 ламає раму. Баланс перевіряє EditMode `AssemblyBalanceTests` (лише шкода заряду). **Удари багаточастинних предметів:** шкода від зіткнення рахується не від імпульсу (важкий седан, маса 108, інакше «добивався» б приземленням), а від зміни швидкості (імпульс / маса): до 6 м/с — без шкоди, далі 3 очки за 1 м/с, не більше 15 % цілісності кузова за один удар (`DestructionSettings`, розділ «Impacts on multi-part objects»). Тож приземлення після поштовху Lv1–Lv3 кузов не ламає, а дуже сильний удар його ще пошкоджує. Звичайні предмети — без змін. Баланс разом із фізикою перевіряє PlayMode `AssemblyBalancePlayModeTests`. Уламки частин входять у бюджет 24 на предмет. Правила префаба: один `BoxCollider` на корені (частини без колайдерів), масштаб кореня 1, кожна частина — окремий дочірній об'єкт; перевіряє **Validate Catalog**. Відоме обмеження v1: колайдер кузова — коробка на весь футпринт, тож авто, що втратило колеса, лишається на тій самій висоті, а не опускається на днище.

## Прогрес
Див. `AGENTS.md` (правила роботи) і git log.

## Тести
Unity: Window ▸ General ▸ Test Runner ▸ EditMode / PlayMode ▸ Run All.
CLI: `Unity.exe -batchmode -nographics -projectPath <path> -runTests -testPlatform EditMode -testResults results.xml` (потрібна активована ліцензія).

## Збірка Android
File ▸ Build Profiles ▸ Android ▸ Switch Platform ▸ Build. Application ID: `com.blastlab.sandbox`, орієнтація — лише landscape, IL2CPP/ARM64. Збірка потребує JDK/SDK/NDK з Unity Hub (Android Build Support).

- **BlastLab ▸ Build ▸ Android Development APK** — dev-збірка з профайлером і оверлеєм FPS (`Builds/Android/blastlab-dev.apk`).
  Перед APK-збіркою `BuildCommands` видаляє старий APK Gradle (`Library/Bee/Android/Prj/*/Gradle/launcher/build/outputs/apk`): інакше Gradle оновлює APK на місці, а замінені записи лишають «мертві» байти (після зміни ассетів TASK 013 APK виріс на 12,9 МБ без нових даних). Решта кешу Gradle/IL2CPP лишається. Збірка з GUI (File ▸ Build Profiles ▸ Build) цього не робить — для точного розміру APK збирайте через меню BlastLab ▸ Build або CLI.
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

## Фон меню та іконка застосунку (TASK 013)
Обидва інструменти рендерять кадр, тож потрібна відеокарта: в Editor або batchmode **без** `-nographics`.
- **BlastLab ▸ Capture Menu Background** — відкриває Sandbox (кар'єр, небо, сонце, пост-обробка), ставить у пам'яті композицію з каталогу (вежа з блоків і предмети поруч; без зарядів), рендерить 1920×1080 з камерою, у якої сонце за спиною (глибина різкості розмиває стіни кар'єру, затемнення під заголовком і віньєтка запікаються в кадр), зберігає `Art/UI/MenuBackground.png` (Sprite, без mip, Clamp, Android ASTC 6×6 ≈ 0,9 МБ) і ставить його в MainMenu ▸ MenuScreen ▸ Background (`AspectRatioFitter` Envelope Parent — кадр обрізається, а не розтягується на 20:9 і 4:3). Sandbox.unity не зберігається. Композиція й камера — константи в `MenuBackgroundCapture.cs`. CLI: `-executeMethod BlastLab.Editor.MenuBackgroundCapture.Capture`; перевірити читабельність меню: `-executeMethod BlastLab.Editor.MenuBackgroundCapture.PreviewMainMenu` → `Logs/MainMenuPreview.png`.
- **BlastLab ▸ Generate App Icon** — рендерить мотив (Wooden Crate з каталогу + абстрактна куля-заряд) у прихованій сцені, малює тло (темне небо, сходинки кар'єру, помаранчеве сяйво теми) і пише в `Art/AppIcon/`: `AppIcon_AdaptiveBackground/Foreground.png` (432×432, мотив у safe zone 66 dp), `AppIcon_Monochrome.png` (шар для themed icons Android 13), `AppIcon_Standalone.png` (1024, PC), `AppIcon_Master.png` (1024, для сторінки в магазині). Призначає їх у Player Settings (Android Adaptive — усі щільності, Standalone — усі розміри); змінюються лише слоти іконок у `ProjectSettings.asset`. Round/Legacy в Unity 6.6 застарілі (minSdk 26 — лише adaptive); monochrome-слота в Player Settings немає, тому його додає `AndroidMonochromeIconPostprocessor` (Editor, `IPostGenerateGradleAndroidProject`): після генерації Gradle-проєкту копіює `AppIcon_Monochrome.png` у `launcher/src/main/res/drawable-nodpi/app_icon_monochrome.png` і дописує `<monochrome android:drawable="@drawable/app_icon_monochrome"/>` у `mipmap-anydpi-v26/app_icon.xml` (і `app_icon_round.xml`, якщо є). Ідемпотентний; якщо файлу чи XML немає — лише попередження в лозі, збірка ніколи не падає. CLI: `-executeMethod BlastLab.Editor.AppIconGenerator.Generate`.
- Після зміни префабів/оточення перезапустіть обидва інструменти; тест `MenuBackgroundAndAppIconTests` перевіряє розміри, імпорт, бюджет і призначення.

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
| Уламки | 300 (до 24 частин у наборі уламків одного предмета; виняток — `block_slab`, 28) | `ScriptableObjects/DestructionSettings.asset` |

- Усі пули створюються на старті сцени (`BoundedPool<T>` в Application), тож вибухи не створюють об'єктів.
- Unity-модуль **Particle System** (вбудований, `com.unity.modules.particlesystem`) увімкнено в `Packages/manifest.json`.

## Як додати новий об'єкт (без коду)
1. Покладіть модель (FBX або префаб) у `Assets/_BlastLab/Art/Models/<назва>/`. Якщо в моделі власні текстури — створіть для неї матеріал URP Lit (або вкажіть матеріал у вікні нижче). CC0-джерела додайте в `Art/Textures/CREDITS.md`.
2. Меню **BlastLab ▸ New Object…**:
   - **Model** — перетягніть модель; розмір у клітинках (0,5 м) і назва підставляться самі (кнопка **Suggest** — заново).
   - **Id** — стабільний ідентифікатор (`block_…`, `prop_…`, `charge_…`; малі латинські літери, цифри, `_`). Після релізу не змінювати: він зберігається в сценах.
   - **Category** — Block / Prop / Charge. Для Charge — **Power level** 1–5 (абстрактний ігровий рівень).
   - **Catalog tab** — вкладка каталогу (`Auto` = за категорією).
   - **Durability** (1–5), **Material** (дерево, бетон, метал, картон, сипке, скло — фізика, пил, звук уламків) і **Break style**:
     *Parts* — модель розлітається на свої частини (одна частина = цілий предмет, як металева бочка);
     *Planks* — ящик на дошки; *Staves* — бочка на клепки; *Panels* — коробка на панелі;
     *Voronoi* — уламки процедурних частин з мешами `Box_*`;
     *Prebuilt* — уламки будує окремий Editor-інструмент разом із моделлю (див. нижче), тут не генеруються. Набір `Prebuilt` може мати **варіанти за стороною удару** (`FractureSet.variants`: назва, `facing` у просторі об'єкта, індекси уламків; кожен уламок — один раз на варіант, обсяг кожного варіанта = обсягу першого ±2 %, найбільший варіант + резерв скіпок ≤ 24 — перевіряє **Validate Catalog**); порожній список = усі уламки. Приклад — сарай у `YardPropsBuilder`.
   - **Keep proportions** — вписати без спотворень (вимкнено = розтягнути на весь розмір).
3. **Create** — інструмент сам створить префаб (pivot унизу по центру, колайдер = розмір), конфіг, запис у каталозі (блоки й пропи — перед зарядами), набір уламків та іконку. Об'єкт одразу з'являється в панелі Sandbox.
4. Перевірка: **BlastLab ▸ Validate Catalog** (пише проблеми в Console) і Test Runner ▸ EditMode.
5. **Бюджет уламків:** найбільший набір уламків (з відірваними частинами) + резерв скіпок (2, якщо матеріал має `chipSet`) ≤ ліміту 24 (`DestructionSettings` ▸ `maxPiecesPerObject`). **Validate Catalog** це перевіряє.

**Тріски й скіпки матеріалу (TASK 015):** у `MaterialKindSettings.asset` для матеріалу є `splinters` (1–2 меші ≤ ~20 трикутників, матеріал URP Particles, кількість при руйнуванні/ударі, розмір, час життя ≤ 2,5 с, швидкість, `maxLive` — сума за всі матеріали ≤ 400) і `chipSet` (звичайний `FractureSet` на 2–4 скіпки ≤ 0,2 м, колайдер ≥ 0,04 м, без варіантів). Порожні поля = без трісок/скіпок. Для дерева все це будує **BlastLab ▸ Build Splinter Assets** (змінюйте константи в `SplinterAssetsBuilder` і запускайте знову), після нового шаблону — **BlastLab ▸ Set Up Splinter Bursts**.

Інші команди меню **BlastLab**: **Generate Fracture Sets** (після зміни префабів), **Rebuild Catalog Icons** (після зміни вигляду), **Build Splinter Assets** і **Set Up Splinter Bursts** (тріски й скіпки).

**Процедурні предмети двору (Prebuilt):** **BlastLab ▸ Build Yard Props** (`Scripts/Editor/YardPropsBuilder.cs`, примітиви — `LowPolyMesh.cs`: дошка, скошений брус, призма з профілю, циліндр) будує сарай, паркан і поштову скриньку з дощок/частин. Він же будує багаточастинні седан і велосипед: кузов (дочірній `Body`, меші вм'ятин пече `DentBaker.cs` — детерміновані зсуви вершин усередину вздовж нормалі, сід з `id`, та сама кількість вершин), частини — дочірні `Part_<name>`, `PartAssembly` на корені, `ScriptableObjects/Assembly/<id>_Assembly.asset` (частини, цілісність, уламки, етапи), меші — `Art/Models/Yard/<id>/`. Власні матеріали (URP Lit без текстур): `Car_Paint`, `Rubber_Dark`, `Glass_Tinted` (непрозоре тоноване скло); велосипед використовує й наявний `SafeChrome`. Кожна частина — окремий уламок набору `ScriptableObjects/Fracture/<id>_Fracture.asset` (стиль `Prebuilt`), а ціла модель — ці ж частини, злиті в один меш із 1–2 матеріалами (`Art/Models/Yard/<id>.asset`, плюс `<id>_Model.prefab`). Префаб: один `BoxCollider` на корені за розміром у клітинках, дочірній `Visual` без колайдерів. Якщо запису в каталозі немає — створюється через `ObjectAuthoring.Create` (перед зарядами); якщо є — оновлюється на місці (GUID, `id` і порядок не змінюються), іконка перерендерюється. Запуск повторюваний: змініть константи в `YardPropsBuilder` і запустіть знову. Бюджети (трикутники на предмет, ≤ 24 уламки) — `Scripts/Editor/YardBudgets.cs`, їх перевіряє **Validate Catalog**. Моделей сараю, дерев'яного паркана й поштової скриньки в Poly Haven немає (є лише сітчастий паркан ~89 тис. трикутників), тому вони процедурні.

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

## Челенджі (TASK 012)
- **Головне меню ▸ Challenges** — список рівнів (картки: назва, найкращі 0–3 зірки, замок). Рівень 1 відкритий завжди, кожен наступний — після хоча б 1 зірки на попередньому. Back (кнопка або Android back) — на рівень вище: рівень → список → меню.
- Рівень — сцена Sandbox з правилами челенджу (`BuildRestrictions`): стартова споруда заблокована (не можна рухати, обертати, видаляти, копіювати), у каталозі лише дозволені заряди, ліміт зарядів рівня, Launch — лише з хоча б одним зарядом. Saves, Bench і debug-тап «розбити блок» вимкнені; кнопки Reset у Launch немає.
- Одна спроба = один Launch: усі розставлені заряди вважаються використаними. Мета — розбити потрібну частку **цілей** (позначені помаранчевим кільцем; ціль зараховується, лише коли розбита). Спроба завершується, щойно цілей достатньо, або коли сцена «вляглася» (`SettleDetector`: немає вибухів у черзі, усе майже нерухоме `settleQuietSeconds`, або таймаут) — після останнього заряду, або (якщо інші заряди гравець так і не підірвав) коли вляглася й від останнього вибуху минуло `unexplodedGraceSeconds`. До першого вибуху таймауту немає. Restart у рівні недоступний — лише Retry.
- Зірки — за кількістю зарядів: ≤ `threeStarCharges` → 3, ≤ `twoStarCharges` → 2, інакше 1. Вікно результату: зірки, «New best!», Next / Retry / Levels; у HUD — заряди, цілі X/N і Retry.
- Прогрес — `Application.persistentDataPath/challenges.json` (найкращі зірки й найменше зарядів на рівень; атомарний запис з `.bak`, `formatVersion` = 1, `JsonChallengeProgressRepository`). Пишеться лише при покращенні рекорду. Записи рівнів, яких уже немає в каталозі, зберігаються.

Структура:
```
Scripts/Domain/Challenges        ChallengeSpec, ChallengeProgress, StarRating, ChallengeResult/Record, ChallengeProgressData, ChallengeCatalog, ChallengeValidator
Scripts/Application              BuildRestrictions, SettleDetector, ChallengeSession, ChallengeRunner, ChallengeProgressService
Scripts/Infrastructure           JsonChallengeProgressRepository (+ DTO)
Scripts/Presentation             ChallengeConfig / ChallengeCatalogConfig / ChallengeSettings (SO), ChallengeSelectView, ChallengeCardView, ChallengeHudView, ChallengeResultView
Scripts/Core                     ChallengeEntry; GameBootstrapper (каталог, прогрес), SandboxBootstrapper.EnterChallenge
ScriptableObjects/Challenges     ChallengeCatalog.asset, ChallengeSettings.asset, challenge_01_tower … challenge_04_card_house.asset
Prefabs/Challenge/TargetMarker   кільце над ціллю (unlit, без колайдера, шар Ignore Raycast)
```

### Як додати рівень
1. **Assets ▸ Create ▸ BlastLab ▸ Challenge** у `ScriptableObjects/Challenges` (`id` — малі латинські літери, цифри, `_`; після релізу не змінювати — він у файлі прогресу).
2. **BlastLab ▸ Challenges ▸ Authoring…** → виберіть рівень → Play (сцена MainMenu → Play, або Sandbox) → збудуйте споруду у вільному режимі → **Capture layout from Play mode** (заряди не копіюються; позначки цілей об'єктів, що не зрушили, зберігаються) → виділіть об'єкти в Hierarchy/Scene → **Mark selected as targets**.
3. У рівні задайте `maxCharges` (1–5), `requiredTargetShare` (0.5–1, округлення вгору), `twoStarCharges` / `threeStarCharges` (3★ ≤ 2★ ≤ max) і `allowedCharges` (порожньо = усі заряди).
4. Додайте рівень у `ChallengeCatalog.asset` (порядок = порядок відкриття) і запустіть **BlastLab ▸ UI ▸ Apply UI Kit to Scenes** — додасть картку в список.
5. Перевірка: **BlastLab ▸ Validate Challenges** і Test Runner (`ChallengeAssetTests`, `ChallengePlayModeTests`, `ChallengeBalanceTests`). Тест `Levels_MatchTheAgreedDesign` фіксує погоджені параметри чотирьох рівнів — оновіть його разом зі зміною дизайну.
6. Баланс: додайте рівень у `ChallengeBalanceTests` (PlayMode) — **еталонний розв'язок на 3★** (має вигравати 3★ у 10 із 10 запусків) і **явно погану спробу** (має програвати). Змінили розкладку рівня — оновіть розв'язки там.
- **Нічого не ставте прямо на ціль**: маркер цілі висить над її верхом і сховається в об'єкті, що стоїть на ній. Validate Challenges і вікно Authoring показують це як попередження; `ShippedLevels_HaveNothingOnTopOfATarget` не пропускає такі рівні в релізні ассети.
- **Невибухлі заряди**: один запуск = одна спроба, усі розміщені заряди вважаються витраченими. Поки частина зарядів ще не підірвана, спроба оцінюється лише коли сцена вляглася **і** від останнього вибуху минуло `unexplodedGraceSeconds` (6 с ігрового часу) — гравець встигає підірвати наступний; після останнього заряду діє звичайне правило «вляглася».
- Камера рівня автоматично наводиться на стартову споруду (межі об'єктів, запас `cameraFramingMargin`, у межах min/max дистанції камери); вільна пісочниця не змінюється.
- **BlastLab ▸ Challenges ▸ Create Missing Assets** створює відсутні ассети (налаштування, 4 рівні з поточними даними — `ChallengeAssetBuilder.Fill`, каталог, маркер); наявні не перезаписує. Змінили рівень вручну — оновіть і `Fill` (`AssetBuilder_RecreatesTheShippedLevels` це перевіряє). Таймінги «вляглася» / пауза на наступний заряд / затримка результату / рамка камери — `ChallengeSettings.asset`.
