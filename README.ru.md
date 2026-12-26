<div align="center">
  <img src="Source/Assets/brand.png" alt="" width="90">
  <h1>ClickNWin</h1>
  <p><a href="README.md">English</a> &nbsp; · &nbsp; <strong>Русский</strong></p>
  <p><strong>Настройте Windows под себя и сохраните свой набор для следующего ПК.</strong></p>
  <p>Windows 11 x64 &nbsp; · &nbsp; .NET Framework 4.8 &nbsp; · &nbsp; Тестовая версия 0.16.1</p>
  <p>
    <a href="https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip"><strong>Скачать для Windows x64</strong></a>
    &nbsp; · &nbsp; <a href="#start">Сборка и запуск</a>
    &nbsp; · &nbsp; <a href="Source/Каталог.md">187 команд</a>
    &nbsp; · &nbsp; <a href="https://github.com/jabrailkhalil/clicknwin/issues">Сообщить об ошибке</a>
  </p>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark.png">
    <img alt="Главная страница ClickNWin с готовыми наборами настроек" src="docs/home-light.png" width="100%">
  </picture>
</div>

## Скачать и запустить

[Портативная версия](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) подходит для большинства ПК. Распакуйте архив целиком и запустите **clicknwin.exe**. Интерфейс на русском языке.

[Расширенный архив](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-offline.zip) дополнительно включает установщики Click’n’Translate, Visual C++ и DirectX, а также инструменты для .NET Framework. Для некоторых операций по-прежнему нужен интернет.

Сборка 0.16.1 не подписана. Контрольные суммы SHA-256 и сведения об ограничениях есть [на странице релиза](https://github.com/jabrailkhalil/clicknwin/releases/latest).

## С чего начать

После переустановки Windows откройте **Базовую настройку**. Здесь можно включить расширения файлов, открывать Проводник на странице «Этот компьютер», убрать подсказки и выбрать программы. ClickNWin покажет, что уже настроено. Перед применением снимите лишние галочки.

Если собираете несколько компьютеров, откройте **Мой набор** и сохраните выбор в JSON. На следующем ПК загрузите файл с диска или из GitHub и проверьте список изменений.

| Задача | Куда зайти |
| --- | --- |
| Установить сразу несколько программ | **Программы** → отметьте приложения → проверьте источники установки |
| Освободить место на диске | **Очистка** → сравните размеры категорий и выберите, что удалить |
| Изменить цвет папок и ярлыков | **Оформление** → **Значки** → выберите цвет и нужные папки |
| Переключать треки с панели задач | **Оформление** → **Панель задач** → настройте положение и прозрачность плеера |
| Управлять запуском при входе | **Автозагрузка** → перетащите ярлык или измените состояние записи |
| Проверить результат | **Журнал действий** → откройте подробности выполненной операции |

| Выбор программ | Оформление Windows |
| :---: | :---: |
| [![Программы в светлой теме](docs/programs.png)](docs/programs.png) | [![Цвета папок в тёмной теме](docs/appearance.png)](docs/appearance.png) |

### Готовые наборы

- [Работа с файлами](Source/Presets/work.json) — расширения, скрытые файлы, копирование пути, Everything и QuickLook.
- [Тёмное оформление](Source/Presets/night.json) — тёмная тема Windows и приложений.
- [Программы автора](Source/Presets/author.json) — [Click’n’Translate](https://github.com/jabrailkhalil/clickntranslate) для перевода текста и снимков экрана и [Softbeam](https://github.com/jabrailkhalil/Softbeam) для подсветки лица на видеозвонках.

<a id="start"></a>
## Сборка и запуск

Распакуйте [ZIP с исходниками](https://github.com/jabrailkhalil/clicknwin/archive/refs/heads/main.zip). Откройте **Windows PowerShell** в папке с этим README. Скрипт использует компилятор .NET Framework из Windows. Устанавливать Visual Studio и Git не требуется.

```powershell
.\Source\build.ps1
.\clicknwin.exe
```

Запускайте приложение с обычными правами. Если операции нужны права администратора, Windows запросит подтверждение. Для загрузки некоторых программ потребуется интернет.

> [!IMPORTANT]
> Перед изменением системных значков создайте точку восстановления и завершите копирование файлов. При обновлении значков может перезапуститься Проводник. После обновления Windows системные значки могут вернуться к исходному виду.

### Горячие клавиши

<kbd>Ctrl</kbd> + <kbd>K</kbd> Поиск &nbsp; · &nbsp; <kbd>Esc</kbd> Очистить поиск &nbsp; · &nbsp; <kbd>F5</kbd> Обновить состояние

## Разработка

Интерфейс написан на C# и WPF. [Каталог команд](Source/Каталог.md) связывает названия в интерфейсе с идентификаторами в коде. После сборки запустите [проверки](Source/Checks) из корня проекта.

```powershell
powershell.exe -NoProfile -STA -File .\Source\Checks\Verify.ps1
```

Условия использования сторонних компонентов приведены в [Source/Libraries](Source/Libraries). Для [Softbeam](Source/Softbeam/README.ru.md) в репозитории есть отдельные исходники и инструкция по сборке.

Если нашли ошибку, [создайте задачу](https://github.com/jabrailkhalil/clicknwin/issues/new). Укажите версию Windows, версию ClickNWin, шаги для повторения и текст ошибки. Перед отправкой скриншота скройте личные данные.

---

Разработчик — [@jabrailkhalil](https://github.com/jabrailkhalil)
