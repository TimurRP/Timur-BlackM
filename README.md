<div align="center">

<img src="https://avatars.githubusercontent.com/u/364170914?s=256&amp;v=4" width="112" height="112" alt="Логотип ТимурРП">

# Тимур РП

### Чёрная Меза

**Однажды Тимур спасёт всех нас...**

Русскоязычный сервер Space Station 14 по мотивам Half-Life: Black Mesa.

[![Discord](https://img.shields.io/badge/Discord-5865F2?style=flat-square&logo=discord&logoColor=white)][discord]
[![Вики](https://img.shields.io/badge/Вики-E9A53B?style=flat-square&logo=bookstack&logoColor=101010)][wiki]
[![Steam](https://img.shields.io/badge/Steam-23262B?style=flat-square&logo=steam&logoColor=white)][steam]
[![Клиент без Steam](https://img.shields.io/badge/Клиент_без_Steam-30363D?style=flat-square)][launcher]

[О проекте](#о-проекте) · [Разработка](#разработка) · [Лицензии](#лицензии)

</div>

---

## О проекте

ТимурРП переносит разворачивается в научно-исследовательском комплексе **"Чёрная Меза"**. Нижние этажи уже заражены существами из мира зен, склады с провизией и материалами остались внизу, а персоналу требуется разобраться, как открывать двери...

<details>
<summary><strong>Почему Тимур РП?</strong></summary>

Скажите, кто вам дороже: я... или мама?...

</details>

## Контрибьют

Мы рады принять вклад от любого человека. Заходите в Discord, если хотите помочь. Не бойтесь просить о помощи!
Только убедитесь, что ваши изменения и PRы соответствуют [руководству по контрибьюту](https://docs.spacestation14.com/en/general-development/codebase-info/pull-request-guidelines.html).

## Разработка

Space Station 14 - ремейк SS13 на собственном движке [RobustToolbox][engine], написанном на C#. Контент ТимурРП развивается на базе [основного проекта SS14][upstream].

Если вы хотите помочь развитию проекта, подайте заявку на волонтёра в нашем [Discord][discord]. Нужны все: программисты, спрайтеры, мапперы, викиводы. Не стесняйтесь пробовать и подавать заявки!

<details>
<summary><strong>Сборка локального билда</strong></summary>

Установите Git, Python и .NET SDK 9, 10.

```shell
git clone https://github.com/TimurRP/Timur-BlackM.git
cd Timur-BlackM
python RUN_THIS.py
dotnet build
```

`RUN_THIS.py` подготавливает зависимости проекта. После сборки на Windows сервер запускается через `runserver.bat`, клиент - через `runclient.bat`.

Все остальные подробности: [руководство разработчика SS14][setup].

</details>

<details>
<summary><strong>Документация движка, прототипов и ресурсов</strong></summary>

- [Документация Space Station 14][docs].
- [Robust Station Image][rsi] - формат спрайтов, состояния, направления и анимации.
- [Robust Generic Attribution][attribution] - указание авторства и лицензий ресурсов.
- [RobustToolbox][engine] - исходный код движка.
- [Space Wizards Federation][upstream] - исходный проект.

</details>

## Лицензии

> [!CAUTION]
> Материалы репозитория распространяются под разными лицензиями. Код Space Wizards Federation, полученный под MIT, сохраняет эту лицензию. Оригинальный код, изменения и ассеты TimurRP Team распространяются на условиях [CLA TimurRP][cla]. Сторонние материалы сохраняют собственные лицензии.
>
> Наши изменения и исходный код могут находиться в одних файлах. Если вам нужен исключительно код Space Wizards Federation, рекомендуется получать его непосредственно из [их репозитория][upstream].

<details>
<summary><strong>Исходный код Space Wizards Federation: MIT</strong></summary>

Условия MIT и уведомления об авторстве сохраняются для соответствующего исходного кода. Текст лицензии находится в [`LICENSES/MIT.TXT`][mit].

</details>

<details>
<summary><strong>Лицензии сторонних ассетов</strong></summary>

Графика, звуки и прочие сторонние ресурсы сохраняют лицензии своих авторов. Конкретные условия и авторство указаны в метаданных ресурсов, соответствующих файлах или каталогах.

</details>

<details>
<summary><strong>Оригинальный контент проекта, всех контрибьютов: CLA</strong></summary>

Условия использования оригинального контента, внесения вкладов и хостинга определяются [CLA][cla].

Правообладатель: **TimurRP Team**. Контакт по вопросам лицензирования: **ss14.timurrp@gmail.com**.

</details>

---

<!-- Ссылки -->
[discord]: https://discord.gg/8bvmPnkTPM
[wiki]: https://wiki.timurrp.space/wiki/%D0%97%D0%B0%D0%B3%D0%BB%D0%B0%D0%B2%D0%BD%D0%B0%D1%8F_%D1%81%D1%82%D1%80%D0%B0%D0%BD%D0%B8%D1%86%D0%B0
[steam]: https://store.steampowered.com/app/1255460/Space_Station_14/
[launcher]: https://spacestation14.io/about/nightlies/
[repository]: https://github.com/TimurRP/Timur-BlackM
[issues]: https://github.com/TimurRP/Timur-BlackM/issues
[cla]: https://github.com/TimurRP/Timur-BlackM/blob/master/LICENSES/CLA.txt
[mit]: https://github.com/TimurRP/Timur-BlackM/blob/master/LICENSES/MIT.TXT
[contributing]: https://github.com/TimurRP/Timur-BlackM/blob/master/CONTRIBUTING.md
[sdk]: https://github.com/TimurRP/Timur-BlackM/blob/master/global.json
[engine]: https://github.com/space-wizards/RobustToolbox
[upstream]: https://github.com/space-wizards/space-station-14
[docs]: https://docs.spacestation14.io/
[setup]: https://docs.spacestation14.com/en/general-development/setup.html
[pr-guide]: https://docs.spacestation14.com/en/general-development/codebase-info/pull-request-guidelines.html
[rsi]: https://docs.spacestation14.com/en/specifications/robust-station-image.html
[attribution]: https://docs.spacestation14.com/en/specifications/robust-generic-attribution.html
