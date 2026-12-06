# AGENTS.md — BlastLab Sandbox

Правила для AI-асистентів. Повні інструкції проєкту — у системному промпті власника; тут стислий виклад.

- Працювати малими TASK (001–011), наступний не починати без підтвердження.
- Архітектура: модульна, data-driven; залежності між asmdef — як у README; без циклів.
- Domain без UnityEngine; бізнес-логіка не в MonoBehaviour; конфіги — ScriptableObject.
- Без глобальних Singleton; явні залежності; pooling для VFX/уламків.
- Продуктивність: спочатку профілювати; без FindObjectOfType у runtime; мінімум GC у гарячих циклах.
- Межі симуляції: тільки абстрактні ігрові ефекти. Жодних реальних характеристик вибухівки/зброї, розрахунків ураження людей чи тварин.
- Не змінювати файли поза завданням, не видаляти без пояснення. Не стверджувати, що збірка успішна, якщо її не запускали.
- Звіт після TASK: що зроблено, файли створено/змінено, рішення, перевірки, що залишилось, як перевірити в Unity.

## Іменування
- Namespace = назва asmdef (`BlastLab.Core`, `BlastLab.Domain`…); один тип на файл, ім'я файлу = ім'я типу.
- Private-поля: `camelCase`; публічне — `PascalCase`; ScriptableObject-конфіги — суфікс `Settings`/`Config`.

## Залежності asmdef
Domain → ∅ (noEngineReferences); Application → Domain; Simulation → Domain; Presentation → Application, Simulation, Domain (+ UnityEngine.UI, Unity.InputSystem); Infrastructure → Domain, Application; Core (composition root) → Domain, Application, Presentation, Simulation, Infrastructure; Editor (лише Editor) → Domain, Simulation, Presentation (+ UnityEngine.UI); Tests (Editor) → усі; Tests.PlayMode → Core, Application, Domain, Presentation, Simulation, Infrastructure (+ UnityEngine.UI, Unity.InputSystem). Циклів немає.

У коді всередині `BlastLab.*` пишіть `UnityEngine.Application`, бо коротке `Application` означає namespace `BlastLab.Application`.

## Тести
Нова логіка в Domain/Application/Core — з EditMode-тестами в `Tests/EditMode` (NUnit). Перед завершенням TASK запускати Test Runner.
