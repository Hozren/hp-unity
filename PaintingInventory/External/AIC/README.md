# Art Institute of Chicago — открытые портреты

В `Portraits/` лежат **49 картин** из открытого собрания Art Institute of
Chicago. Они используются в зале с летающими лестницами как чистая замена
повреждённым, обрезанным и дублирующимся исходникам HP2/HP1/PoA.

## Источник и лицензия

- каталог: [Art Institute of Chicago](https://www.artic.edu/);
- поиск кандидатов: `https://api.artic.edu/api/v1/artworks/search?q=portrait%20painting`
  с фильтром `is_public_domain=true` и полями `id, title, image_id,
  artist_display, date_display, medium_display, classification_title`;
- изображения получены **27.12.2026** через открытый IIIF-сервер AIC:
  `https://www.artic.edu/iiif/2/<image_id>/full/843,/0/default.jpg`;
- у всех 49 записей API стоит `is_public_domain=true`; это произведения
  общественного достояния (AIC Open Access);
- исходные файлы в `Portraits/` — JPEG шириной 843 px (у части работ
  исходник меньше); генератор уменьшает их до 640 px по длинной стороне
  только в чистой библиотеке.

## Файлы

- `Portraits/AIC_<id>_<название>.jpg` — 49 репродукций;
- `manifest.csv` — `file, id, title, artist, date, medium, image_id, width,
  height, sha256, source_page, image_url` для каждого файла;
- `replacements.csv` — какие именно исходники заменены, на какую картину и
  почему: `duplicate`, `lowres_or_fragment`, `near_duplicate`,
  `incomplete_decoration`, `residual_old_frame`, `transparent_holes`,
  `source_truncated_by_atlas`.

## Что заменено

Замены применяются в памяти при сборке панелей, исходные `.u`/`.uax`-пакеты
не меняются. В зале заменены 49 исходников: дубликаты, слишком мелкие или обрезанные
фрагменты, портреты с крупными дырами прозрачности и два исходника с
остатками старых рамок. Отдельный случай — женщина с раффом в `GRS_883`:
её исходник обрезан верхним краем самой атласной текстуры (головы в текстуре
уже нет), поэтому она заменена полным портретом Paulus Moreelse
`AIC_80539_Portrait_of_a_Young_Lady.jpg`. Точное соответствие «удалённый источник → новая
картина» находится в `replacements.csv`.
