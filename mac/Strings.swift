// Made by strings.py – do not edit by hand. Order: de, es, fr, pl, pt, ru, sv
let TEXTS = #"""
{
"There isn't enough space on the disk": [
"Auf der Festplatte ist nicht genug Platz",
"No hay espacio suficiente en el disco",
"Il n'y a pas assez de place sur le disque",
"Na dysku jest za mało miejsca",
"Não há espaço suficiente no disco",
"На диске не хватает места",
"Det finns inte plats på disken"
],
"Couldn't save the pictures. Is there enough space on the disk?": [
"Die Bilder konnten nicht gespeichert werden. Ist genug Platz auf der Festplatte?",
"No se pudieron guardar las imágenes. ¿Hay espacio en el disco?",
"Impossible d'enregistrer les images. Y a-t-il assez de place sur le disque ?",
"Nie udało się zapisać obrazów. Czy na dysku jest miejsce?",
"Não foi possível salvar as imagens. Há espaço no disco?",
"Не удалось сохранить картинки. Хватает ли места на диске?",
"Kunde inte spara bilderna. Finns det plats på disken?"
],
"Couldn't download. Check your internet connection and try again.": [
"Download fehlgeschlagen. Prüfe die Internetverbindung und versuche es erneut.",
"No se pudo descargar. Comprueba tu conexión e inténtalo de nuevo.",
"Téléchargement impossible. Vérifiez votre connexion et réessayez.",
"Nie udało się pobrać. Sprawdź połączenie i spróbuj ponownie.",
"Não foi possível baixar. Verifique a conexão e tente de novo.",
"Не удалось скачать. Проверьте интернет и попробуйте ещё раз.",
"Kunde inte hämta. Kontrollera internet och försök igen."
],
"Unpacking…": [
"Wird entpackt…",
"Descomprimiendo…",
"Décompression…",
"Rozpakowywanie…",
"Descompactando…",
"Распаковка…",
"Packar upp…"
],
"No connection, trying again…": [
"Keine Verbindung, neuer Versuch…",
"Sin conexión, reintentando…",
"Pas de connexion, nouvel essai…",
"Brak połączenia, ponawiam…",
"Sem conexão, tentando de novo…",
"Нет связи, пробуем снова…",
"Ingen anslutning, försöker igen…"
],
"Waiting for the one you picked…": [
"Wartet auf die von dir gewählte…",
"Esperando a la que elegiste…",
"Attend celui que vous avez choisi…",
"Czeka na wybrany przez Ciebie…",
"Esperando a que você escolheu…",
"Ждёт выбранный вами…",
"Väntar på den du valde…"
],
"{} of {} MB": [
"{} von {} MB",
"{} de {} MB",
"{} sur {} Mo",
"{} z {} MB",
"{} de {} MB",
"{} из {} МБ",
"{} av {} MB"
],
"Connecting…": [
"Verbinden…",
"Conectando…",
"Connexion…",
"Łączenie…",
"Conectando…",
"Подключение…",
"Ansluter…"
],
"The download was damaged. Try again": [
"Der Download war beschädigt. Versuche es noch einmal",
"La descarga estaba dañada. Inténtalo de nuevo",
"Le téléchargement était endommagé. Réessayez",
"Pobrany plik był uszkodzony. Spróbuj ponownie",
"O download estava danificado. Tente de novo",
"Загрузка повреждена. Попробуйте ещё раз",
"Hämtningen blev skadad. Försök igen"
],
"Pick a landscape first.": [
"Wähle zuerst eine Landschaft.",
"Elige primero un paisaje.",
"Choisissez d'abord un paysage.",
"Najpierw wybierz krajobraz.",
"Escolha primeiro uma paisagem.",
"Сначала выберите пейзаж.",
"Välj ett landskap först."
],
"Uninstall Dayscape…": [
"Dayscape deinstallieren…",
"Desinstalar Dayscape…",
"Désinstaller Dayscape…",
"Odinstaluj Dayscape…",
"Desinstalar o Dayscape…",
"Удалить Dayscape…",
"Avinstallera Dayscape…"
],
"Dayscape goes away with all its themes and settings, and your old wallpaper comes back. Your own photos are not touched.": [
"Dayscape verschwindet mit allen Designs und Einstellungen, und dein alter Hintergrund kommt zurück. Deine eigenen Fotos bleiben unberührt.",
"Dayscape desaparece con todos sus temas y ajustes, y vuelve tu fondo anterior. Tus propias fotos no se tocan.",
"Dayscape disparaît avec tous ses thèmes et réglages, et votre ancien fond d'écran revient. Vos propres photos ne sont pas touchées.",
"Dayscape znika razem ze wszystkimi motywami i ustawieniami, a poprzednia tapeta wraca. Twoje własne zdjęcia pozostają nietknięte.",
"O Dayscape desaparece com todos os temas e ajustes, e seu papel de parede antigo volta. Suas próprias fotos não são alteradas.",
"Dayscape исчезнет вместе со всеми темами и настройками, а прежние обои вернутся. Ваши собственные фото не затрагиваются.",
"Dayscape försvinner med alla teman och inställningar, och din gamla bakgrund kommer tillbaka. Dina egna foton rörs inte."
],
"Remove": [
"Entfernen",
"Quitar",
"Retirer",
"Usuń",
"Remover",
"Убрать",
"Ta bort"
],
"Cancel": [
"Abbrechen",
"Cancelar",
"Annuler",
"Anuluj",
"Cancelar",
"Отмена",
"Avbryt"
],
"This landscape is in use. Pick another one first.": [
"Diese Landschaft wird benutzt. Wähle zuerst eine andere.",
"Este paisaje está en uso. Elige otro primero.",
"Ce paysage est utilisé. Choisissez-en d'abord un autre.",
"Ten krajobraz jest w użyciu. Najpierw wybierz inny.",
"Esta paisagem está em uso. Escolha outra primeiro.",
"Этот пейзаж используется. Сначала выберите другой.",
"Landskapet används. Välj ett annat först."
],
"Couldn't find that place.": [
"Der Ort wurde nicht gefunden.",
"No se encontró ese lugar.",
"Lieu introuvable.",
"Nie znaleziono tego miejsca.",
"Lugar não encontrado.",
"Место не найдено.",
"Hittade inte platsen."
],
"Stop the download": [
"Download abbrechen",
"Detener la descarga",
"Arrêter le téléchargement",
"Zatrzymaj pobieranie",
"Parar o download",
"Остановить загрузку",
"Avbryt hämtningen"
],
"Use this landscape": [
"Diese Landschaft verwenden",
"Usar este paisaje",
"Utiliser ce paysage",
"Użyj tego krajobrazu",
"Usar esta paisagem",
"Использовать этот пейзаж",
"Använd landskapet"
],
"Download {} in 8K and use it": [
"{} in 8K laden und verwenden",
"Descargar {} en 8K y usarlo",
"Télécharger {} en 8K et l'utiliser",
"Pobierz {} w 8K i użyj",
"Baixar {} em 8K e usar",
"Скачать {} в 8K и применить",
"Hämta {} i 8K och använd det"
],
"Made by Dayscape with AI, for every time of day": [
"Von Dayscape mit KI gemacht, für jede Tageszeit",
"Hecho por Dayscape con IA, para cada momento del día",
"Créé par Dayscape avec l'IA, pour chaque moment de la journée",
"Stworzone przez Dayscape z pomocą AI, na każdą porę dnia",
"Feito pelo Dayscape com IA, para cada hora do dia",
"Создано Dayscape с помощью ИИ, для любого времени суток",
"Gjord av Dayscape med AI, för varje tid på dygnet"
],
"Move to Trash": [
"In den Papierkorb legen",
"Mover a la papelera",
"Placer dans la corbeille",
"Przenieś do Kosza",
"Mover para o Lixo",
"Переместить в Корзину",
"Flytta till papperskorgen"
],
"Drag to see the whole day. The wallpaper stays where you let go": [
"Ziehen, um den ganzen Tag zu sehen. Das Hintergrundbild bleibt, wo du loslässt",
"Arrastra para ver todo el día. El fondo se queda donde sueltes",
"Faites glisser pour voir la journée. Le fond reste là où vous relâchez",
"Przeciągnij, by zobaczyć cały dzień. Tapeta zostanie tam, gdzie puścisz",
"Arraste para ver o dia inteiro. O papel de parede fica onde você soltar",
"Перетащите, чтобы увидеть весь день. Обои останутся там, где вы отпустите",
"Dra för att se hela dygnet. Bakgrunden stannar där du släpper"
],
"Time of day": [
"Tageszeit",
"Hora del día",
"Moment de la journée",
"Pora dnia",
"Hora do dia",
"Время суток",
"Tid på dygnet"
],
"left alone": [
"in Ruhe",
"en paz",
"tranquille",
"w spokoju",
"em paz",
"не трогать",
"orörd"
],
"Choose a landscape for {}": [
"Landschaft für {} wählen",
"Elegir un paisaje para {}",
"Choisir un paysage pour {}",
"Wybierz krajobraz dla {}",
"Escolher uma paisagem para {}",
"Выбрать пейзаж для {}",
"Välj landskap för {}"
],
"Same on all screens": [
"Auf allen Bildschirmen gleich",
"Igual en todas las pantallas",
"Le même sur tous les écrans",
"Ten sam na wszystkich ekranach",
"Igual em todos os ecrãs",
"Одинаково на всех экранах",
"Samma på alla skärmar"
],
"Follow the sun again": [
"Wieder der Sonne folgen",
"Volver a seguir al sol",
"Suivre à nouveau le soleil",
"Znów podążaj za słońcem",
"Voltar a seguir o sol",
"Снова следовать за солнцем",
"Följ solen igen"
],
"Leave this screen alone": [
"Diesen Bildschirm in Ruhe lassen",
"Dejar esta pantalla en paz",
"Laisser cet écran tranquille",
"Zostaw ten ekran w spokoju",
"Deixar este ecrã em paz",
"Не трогать этот экран",
"Lämna skärmen orörd"
],
"Hide the moon": [
"Mond ausblenden",
"Ocultar la luna",
"Masquer la lune",
"Ukryj księżyc",
"Ocultar a lua",
"Скрыть луну",
"Dölj månen"
],
"Show the moon": [
"Mond anzeigen",
"Mostrar la luna",
"Afficher la lune",
"Pokaż księżyc",
"Mostrar a lua",
"Показать луну",
"Visa månen"
],
"Hide the sun": [
"Sonne ausblenden",
"Ocultar el sol",
"Masquer le soleil",
"Ukryj słońce",
"Ocultar o sol",
"Скрыть солнце",
"Dölj solen"
],
"Show the sun": [
"Sonne anzeigen",
"Mostrar el sol",
"Afficher le soleil",
"Pokaż słońce",
"Mostrar o sol",
"Показать солнце",
"Visa solen"
],
"Click to choose a landscape just for this screen · Right-click for more": [
"Klicken, um nur für diesen Bildschirm eine Landschaft zu wählen · Rechtsklick für mehr",
"Haz clic para elegir un paisaje solo para esta pantalla · Clic derecho para más",
"Cliquez pour choisir un paysage pour cet écran seulement · Clic droit pour plus",
"Kliknij, aby wybrać krajobraz tylko dla tego ekranu · Prawy przycisk: więcej",
"Clique para escolher uma paisagem só para este ecrã · Clique direito para mais",
"Нажмите, чтобы выбрать пейзаж только для этого экрана · Правый клик — ещё",
"Klicka för att välja landskap bara för den här skärmen · Högerklicka för mer"
],
"Your desktop at the time below – every screen, as it will look": [
"Dein Desktop zur unten gewählten Zeit – jeder Bildschirm, so wie er aussehen wird",
"Tu escritorio a la hora de abajo – cada pantalla, tal como se verá",
"Ton bureau à l'heure ci-dessous – chaque écran, tel qu'il apparaîtra",
"Twój pulpit o godzinie poniżej – każdy ekran tak, jak będzie wyglądał",
"Sua área de trabalho no horário abaixo – cada tela, como vai ficar",
"Ваш рабочий стол во время ниже – каждый экран, как он будет выглядеть",
"Ditt skrivbord vid tiden nedan – alla skärmar, precis som det blir"
],
"Donate": [
"Spenden",
"Donar",
"Faire un don",
"Wesprzyj",
"Doar",
"Поддержать",
"Donera"
],
"Dayscape is free. A small gift keeps it going": [
"Dayscape ist kostenlos. Eine kleine Spende hält es am Laufen",
"Dayscape es gratis. Un pequeño regalo lo mantiene vivo",
"Dayscape est gratuit. Un petit don l'aide à continuer",
"Dayscape jest darmowy. Mały datek pomaga go rozwijać",
"O Dayscape é grátis. Uma pequena doação ajuda a mantê-lo",
"Dayscape бесплатен. Небольшой подарок помогает ему жить",
"Dayscape är gratis. En liten gåva hjälper appen att leva vidare"
],
"On": [
"Ein",
"Sí",
"Activé",
"Wł.",
"Ligado",
"Вкл.",
"På"
],
"Off": [
"Aus",
"No",
"Désactivé",
"Wył.",
"Desligado",
"Выкл.",
"Av"
],
"Off puts your old wallpaper back": [
"Aus bringt dein altes Hintergrundbild zurück",
"Al apagarlo vuelve tu fondo anterior",
"Désactiver remet votre ancien fond d'écran",
"Wyłączenie przywraca poprzednią tapetę",
"Desligar traz de volta o papel de parede antigo",
"При выключении вернутся прежние обои",
"Av ger tillbaka din gamla bakgrund"
],
"Playing your day": [
"Dein Tag läuft",
"Reproduciendo tu día",
"Votre journée défile",
"Odtwarzanie dnia",
"A reproduzir o seu dia",
"Ваш день идёт",
"Spelar upp ditt dygn"
],
"Stopped here": [
"Hier angehalten",
"Detenido aquí",
"Arrêté ici",
"Zatrzymano tutaj",
"Parado aqui",
"Остановлено здесь",
"Står still här"
],
"follows the sun": [
"folgt der Sonne",
"sigue al sol",
"suit le soleil",
"podąża za słońcem",
"segue o sol",
"следует за солнцем",
"följer solen"
],
"Play the whole day in ten seconds": [
"Den ganzen Tag in zehn Sekunden abspielen",
"Ver todo el día en diez segundos",
"Voir toute la journée en dix secondes",
"Odtwórz cały dzień w dziesięć sekund",
"Ver o dia inteiro em dez segundos",
"Показать весь день за десять секунд",
"Spela upp hela dygnet på tio sekunder"
],
"Automatic": [
"Automatisch",
"Automático",
"Automatique",
"Automatycznie",
"Automático",
"Автоматически",
"Automatiskt"
],
"Back to now, and the wallpaper follows the sun": [
"Zurück zu jetzt, das Hintergrundbild folgt der Sonne",
"Vuelve a ahora y el fondo sigue al sol",
"Retour à maintenant, le fond suit le soleil",
"Powrót do teraz, tapeta podąża za słońcem",
"Volta para agora, e o papel de parede segue o sol",
"Вернуться к текущему времени, обои следуют за солнцем",
"Tillbaka till nu, och bakgrunden följer solen"
],
"Wallpapers that follow the sun": [
"Hintergründe, die der Sonne folgen",
"Fondos que siguen al sol",
"Des fonds d'écran qui suivent le soleil",
"Tapety, które podążają za słońcem",
"Papéis de parede que seguem o sol",
"Обои, которые следуют за солнцем",
"Bakgrundsbilder som följer solen"
],
"Click a landscape. It downloads and becomes your wallpaper.": [
"Klicke auf eine Landschaft. Sie wird geladen und dein Hintergrundbild.",
"Haz clic en un paisaje. Se descarga y se convierte en tu fondo.",
"Cliquez sur un paysage. Il se télécharge et devient votre fond d'écran.",
"Kliknij krajobraz. Pobierze się i stanie się tapetą.",
"Clique em uma paisagem. Ela é baixada e vira seu papel de parede.",
"Нажмите на пейзаж. Он скачается и станет вашими обоями.",
"Klicka på ett landskap. Det hämtas och blir din bakgrund."
],
"Stay at this picture": [
"Bei diesem Bild bleiben",
"Quedarse en esta imagen",
"Rester sur cette image",
"Zostań przy tym obrazie",
"Ficar nesta imagem",
"Остановиться на этой картинке",
"Stanna vid den här bilden"
],
"Where are you?": [
"Wo bist du?",
"¿Dónde estás?",
"Où es-tu ?",
"Gdzie jesteś?",
"Onde você está?",
"Где вы?",
"Var är du?"
],
"The sun rises and sets at different times in different places.": [
"Die Sonne geht an jedem Ort zu anderen Zeiten auf und unter.",
"El sol sale y se pone a horas distintas en cada lugar.",
"Le soleil se lève et se couche à des heures différentes selon le lieu.",
"Słońce wschodzi i zachodzi w różnych miejscach o różnej porze.",
"O sol nasce e se põe em horas diferentes em cada lugar.",
"В разных местах солнце встаёт и садится в разное время.",
"Solen går upp och ner vid olika tider på olika platser."
],
"Search for a city": [
"Nach einer Stadt suchen",
"Buscar una ciudad",
"Chercher une ville",
"Wyszukaj miasto",
"Procurar uma cidade",
"Найти город",
"Sök efter en stad"
],
"Find my location": [
"Meinen Standort finden",
"Encontrar mi ubicación",
"Trouver ma position",
"Znajdź moją lokalizację",
"Encontrar minha localização",
"Найти моё местоположение",
"Hitta min plats"
],
"macOS asks you first. The place stays on your Mac": [
"macOS fragt dich zuerst. Der Ort bleibt auf deinem Mac",
"macOS te preguntará antes. El lugar se queda en tu Mac",
"macOS vous demande d'abord. Le lieu reste sur votre Mac",
"macOS najpierw zapyta. Miejsce zostaje na Twoim Macu",
"O macOS pergunta antes. O lugar fica no seu Mac",
"macOS сначала спросит. Место остаётся на вашем Mac",
"macOS frågar dig först. Platsen stannar på din Mac"
],
"Add Picture": [
"Bild hinzufügen",
"Añadir imagen",
"Ajouter une image",
"Dodaj zdjęcie",
"Adicionar imagem",
"Добавить изображение",
"Lägg till bild"
],
"Change the city the sun follows": [
"Stadt ändern, nach der sich die Sonne richtet",
"Cambiar la ciudad que sigue el sol",
"Changer la ville que suit le soleil",
"Zmień miasto, według którego świeci słońce",
"Mudar a cidade que o sol segue",
"Изменить город, по которому идёт солнце",
"Byt stad som solen följer"
],
"Start at login": [
"Bei der Anmeldung starten",
"Abrir al iniciar sesión",
"Ouvrir à la connexion",
"Uruchamiaj przy logowaniu",
"Abrir ao iniciar sessão",
"Запускать при входе",
"Starta vid inloggning"
],
"So the wallpaper follows the sun after a restart too": [
"Damit das Hintergrundbild auch nach einem Neustart der Sonne folgt",
"Así el fondo sigue al sol también tras reiniciar",
"Pour que le fond suive le soleil même après un redémarrage",
"Aby tapeta podążała za słońcem także po ponownym uruchomieniu",
"Para o papel de parede seguir o sol também após reiniciar",
"Чтобы обои следовали за солнцем и после перезагрузки",
"Så att bakgrunden följer solen även efter en omstart"
],
"Close": [
"Schließen",
"Cerrar",
"Fermer",
"Zamknij",
"Fechar",
"Закрыть",
"Stäng"
],
"Quit": [
"Beenden",
"Salir",
"Quitter",
"Zakończ",
"Sair",
"Выйти",
"Avsluta"
],
"Edit": [
"Bearbeiten",
"Edición",
"Édition",
"Edycja",
"Editar",
"Правка",
"Redigera"
],
"Cut": [
"Ausschneiden",
"Cortar",
"Couper",
"Wytnij",
"Recortar",
"Вырезать",
"Klipp ut"
],
"Copy": [
"Kopieren",
"Copiar",
"Copier",
"Kopiuj",
"Copiar",
"Копировать",
"Kopiera"
],
"Paste": [
"Einsetzen",
"Pegar",
"Coller",
"Wklej",
"Colar",
"Вставить",
"Klistra in"
],
"Select All": [
"Alles auswählen",
"Seleccionar todo",
"Tout sélectionner",
"Zaznacz wszystko",
"Selecionar tudo",
"Выбрать все",
"Markera allt"
],
"Open Dayscape": [
"Dayscape öffnen",
"Abrir Dayscape",
"Ouvrir Dayscape",
"Otwórz Dayscape",
"Abrir o Dayscape",
"Открыть Dayscape",
"Öppna Dayscape"
],
"Dynamic – follows the sun": [
"Dynamisch – folgt der Sonne",
"Dinámico – sigue al sol",
"Dynamique – suit le soleil",
"Dynamiczna – podąża za słońcem",
"Dinâmico – segue o sol",
"Динамические – следуют за солнцем",
"Dynamisk – följer solen"
],
"Day": [
"Tag",
"Día",
"Jour",
"Dzień",
"Dia",
"День",
"Dag"
],
"Night": [
"Nacht",
"Noche",
"Nuit",
"Noc",
"Noite",
"Ночь",
"Natt"
],
"Turn off Dayscape": [
"Dayscape ausschalten",
"Apagar Dayscape",
"Désactiver Dayscape",
"Wyłącz Dayscape",
"Desligar o Dayscape",
"Выключить Dayscape",
"Stäng av Dayscape"
],
"Couldn't read the pictures": [
"Die Bilder konnten nicht gelesen werden",
"No se pudieron leer las imágenes",
"Impossible de lire les images",
"Nie udało się odczytać obrazów",
"Não foi possível ler as imagens",
"Не удалось прочитать картинки",
"Kunde inte läsa bilderna"
],
"That isn't a dynamic theme": [
"Das ist kein dynamisches Thema",
"Eso no es un tema dinámico",
"Ce n'est pas un thème dynamique",
"To nie jest dynamiczny motyw",
"Isso não é um tema dinâmico",
"Это не динамическая тема",
"Det är inget dynamiskt tema"
],
"Looking…": [
"Suche…",
"Buscando…",
"Recherche…",
"Szukam…",
"Procurando…",
"Поиск…",
"Söker…"
],
"Couldn't find you. Turn on Location Services in System Settings, or search for your city.": [
"Dein Standort wurde nicht gefunden. Aktiviere die Ortungsdienste in den Systemeinstellungen oder suche deine Stadt.",
"No se te encontró. Activa la localización en Ajustes del Sistema o busca tu ciudad.",
"Position introuvable. Activez le service de localisation dans Réglages Système ou cherchez votre ville.",
"Nie udało się Cię znaleźć. Włącz usługi lokalizacji w Ustawieniach systemowych albo wyszukaj miasto.",
"Não foi possível localizar você. Ative os Serviços de Localização nos Ajustes do Sistema ou busque sua cidade.",
"Не удалось вас найти. Включите службы геолокации в Системных настройках или найдите свой город.",
"Kunde inte hitta dig. Slå på Platstjänster i Systeminställningar, eller sök efter din stad."
],
"A .heic from macOS, a .ddw theme, several photos of one place, or a single photo": [
"Eine .heic-Datei aus macOS, ein .ddw-Thema, mehrere Fotos eines Ortes oder ein einzelnes Foto",
"Un .heic de macOS, un tema .ddw, varias fotos de un lugar o una sola foto",
"Un .heic de macOS, un thème .ddw, plusieurs photos d'un lieu ou une seule photo",
"Plik .heic z macOS, motyw .ddw, kilka zdjęć jednego miejsca albo jedno zdjęcie",
"Um .heic do macOS, um tema .ddw, várias fotos de um lugar ou uma única foto",
"Файл .heic из macOS, тема .ddw, несколько фото одного места или одно фото",
"En .heic från macOS, ett .ddw-tema, flera foton av samma plats eller ett enda foto"
],
"You already have {}": [
"{} hast du schon",
"Ya tienes {}",
"Vous avez déjà {}",
"Masz już {}",
"Você já tem {}",
"{} у вас уже есть",
"Du har redan {}"
],
"You have the latest version": [
"Du hast die neueste Version",
"Tienes la última versión",
"Vous avez la dernière version",
"Masz najnowszą wersję",
"Você tem a versão mais recente",
"У вас последняя версия",
"Du har senaste versionen"
],
"No answer – check your internet": [
"Keine Antwort – Internet prüfen",
"Sin respuesta: revisa internet",
"Pas de réponse – vérifiez internet",
"Brak odpowiedzi – sprawdź internet",
"Sem resposta – verifique a internet",
"Нет ответа – проверьте интернет",
"Inget svar – kontrollera internet"
],
"Move Dayscape to Applications, open it there and try again.": [
"Bewege Dayscape in „Programme“, öffne es dort und versuche es erneut.",
"Mueve Dayscape a Aplicaciones, ábrelo allí e inténtalo de nuevo.",
"Placez Dayscape dans Applications, ouvrez-le là et réessayez.",
"Przenieś Dayscape do Aplikacji, otwórz go tam i spróbuj ponownie.",
"Mova o Dayscape para Aplicativos, abra-o lá e tente de novo.",
"Переместите Dayscape в «Программы», откройте его там и попробуйте ещё раз.",
"Flytta Dayscape till Program, öppna den där och försök igen."
],
"Update failed": [
"Aktualisierung fehlgeschlagen",
"La actualización falló",
"La mise à jour a échoué",
"Aktualizacja nie powiodła się",
"A atualização falhou",
"Не удалось обновить",
"Uppdateringen misslyckades"
],
"Nothing was changed. Try again later.": [
"Es wurde nichts geändert. Versuche es später noch einmal.",
"No se cambió nada. Inténtalo más tarde.",
"Rien n'a été modifié. Réessaie plus tard.",
"Nic nie zostało zmienione. Spróbuj później.",
"Nada foi alterado. Tente de novo mais tarde.",
"Ничего не изменилось. Попробуйте позже.",
"Inget ändrades. Försök igen senare."
],
"Updating Dayscape…": [
"Dayscape wird aktualisiert…",
"Actualizando Dayscape…",
"Mise à jour de Dayscape…",
"Aktualizowanie Dayscape…",
"Atualizando o Dayscape…",
"Обновление Dayscape…",
"Uppdaterar Dayscape…"
],
"Dayscape {} is available": [
"Dayscape {} ist verfügbar",
"Dayscape {} está disponible",
"Dayscape {} est disponible",
"Dostępny jest Dayscape {}",
"O Dayscape {} está disponível",
"Доступен Dayscape {}",
"Dayscape {} finns"
],
"Update": [
"Aktualisieren",
"Actualizar",
"Mettre à jour",
"Aktualizuj",
"Atualizar",
"Обновить",
"Uppdatera"
],
"Downloads and installs the new version. Your themes and settings are kept.": [
"Lädt die neue Version herunter und installiert sie. Deine Themen und Einstellungen bleiben erhalten.",
"Descarga e instala la nueva versión. Tus temas y ajustes se conservan.",
"Télécharge et installe la nouvelle version. Tes thèmes et réglages sont conservés.",
"Pobiera i instaluje nową wersję. Twoje motywy i ustawienia zostaną zachowane.",
"Baixa e instala a nova versão. Seus temas e configurações são mantidos.",
"Загружает и устанавливает новую версию. Ваши темы и настройки сохранятся.",
"Hämtar och installerar den nya versionen. Dina teman och inställningar finns kvar."
],
"Your city, the moon, transitions, lock screen, language and more": [
"Deine Stadt, der Mond, Übergänge, Sperrbildschirm, Sprache und mehr",
"Tu ciudad, la luna, las transiciones, la pantalla de bloqueo, el idioma y más",
"Votre ville, la lune, les transitions, l'écran de verrouillage, la langue et plus",
"Twoje miasto, księżyc, przejścia, ekran blokady, język i więcej",
"Sua cidade, a lua, transições, tela de bloqueio, idioma e mais",
"Ваш город, луна, переходы, экран блокировки, язык и другое",
"Din stad, månen, övergångar, låsskärm, språk och mer"
],
"Settings": [
"Einstellungen",
"Ajustes",
"Paramètres",
"Ustawienia",
"Configurações",
"Настройки",
"Inställningar"
],
"Get the rest": [
"Den Rest laden",
"Obtener el resto",
"Obtenir le reste",
"Pobierz resztę",
"Baixar o resto",
"Скачать остальное",
"Hämta resten"
],
"New pictures": [
"Neue Bilder",
"Nuevas imágenes",
"Nouvelles images",
"Nowe obrazy",
"Novas imagens",
"Новые изображения",
"Nya bilder"
],
"Click to download": [
"Klicken zum Herunterladen",
"Haz clic para descargar",
"Clique pour télécharger",
"Kliknij, aby pobrać",
"Clique para baixar",
"Нажмите, чтобы загрузить",
"Klicka för att hämta"
],
"You can also drop them on the window": [
"Du kannst sie auch auf das Fenster ziehen",
"También puedes soltarlas en la ventana",
"Vous pouvez aussi les déposer sur la fenêtre",
"Możesz je też upuścić na okno",
"Você também pode soltá-las na janela",
"Их можно и перетащить в окно",
"Du kan också släppa dem på fönstret"
],
"Done": [
"Fertig",
"Listo",
"Terminé",
"Gotowe",
"OK",
"Готово",
"Klar"
],
"Dayscape is on": [
"Dayscape ist an",
"Dayscape está activado",
"Dayscape est activé",
"Dayscape jest włączony",
"O Dayscape está ligado",
"Dayscape включён",
"Dayscape är på"
],
"Dayscape is off": [
"Dayscape ist aus",
"Dayscape está desactivado",
"Dayscape est désactivé",
"Dayscape jest wyłączony",
"O Dayscape está desligado",
"Dayscape выключен",
"Dayscape är av"
],
"Your wallpaper follows the sun in {}": [
"Dein Hintergrund folgt der Sonne in {}",
"Tu fondo sigue al sol en {}",
"Ton fond d'écran suit le soleil à {}",
"Twoja tapeta podąża za słońcem w: {}",
"Seu papel de parede segue o sol em {}",
"Ваши обои следуют за солнцем: {}",
"Din bakgrund följer solen i {}"
],
"Sunrise {} · Sunset {}": [
"Sonnenaufgang {} · Sonnenuntergang {}",
"Amanecer {} · Atardecer {}",
"Lever {} · Coucher {}",
"Wschód {} · Zachód {}",
"Nascer do sol {} · Pôr do sol {}",
"Восход {} · Закат {}",
"Soluppgång {} · Solnedgång {}"
],
"Sunrise and sunset are worked out for this place": [
"Sonnenauf- und -untergang werden für diesen Ort berechnet",
"El amanecer y el atardecer se calculan para este lugar",
"Le lever et le coucher du soleil sont calculés pour ce lieu",
"Wschód i zachód słońca są liczone dla tego miejsca",
"O nascer e o pôr do sol são calculados para este lugar",
"Восход и закат рассчитываются для этого места",
"Soluppgång och solnedgång räknas ut för den här platsen"
],
"Change": [
"Ändern",
"Cambiar",
"Changer",
"Zmień",
"Mudar",
"Изменить",
"Ändra"
],
"Wallpaper": [
"Hintergrund",
"Fondo",
"Fond d'écran",
"Tapeta",
"Papel de parede",
"Обои",
"Bakgrund"
],
"Transitions": [
"Übergänge",
"Transiciones",
"Transitions",
"Przejścia",
"Transições",
"Переходы",
"Övergångar"
],
"How long one picture takes to fade into the next": [
"Wie lange ein Bild braucht, um in das nächste überzublenden",
"Cuánto tarda una imagen en fundirse con la siguiente",
"Le temps qu'il faut à une image pour se fondre dans la suivante",
"Jak długo jeden obraz przechodzi w następny",
"Quanto tempo uma imagem leva para se misturar com a próxima",
"Сколько времени одно изображение переходит в следующее",
"Hur lång tid det tar för en bild att tona över i nästa"
],
"Slow (1 hour)": [
"Langsam (1 Std.)",
"Lento (1 hora)",
"Lent (1 heure)",
"Wolno (1 godz.)",
"Lento (1 hora)",
"Медленно (1 час)",
"Långsam (1 timme)"
],
"Medium (20 min)": [
"Mittel (20 Min.)",
"Medio (20 min)",
"Moyen (20 min)",
"Średnio (20 min)",
"Médio (20 min)",
"Средне (20 мин)",
"Medel (20 min)"
],
"Quick": [
"Schnell",
"Rápido",
"Rapide",
"Szybko",
"Rápido",
"Быстро",
"Snabb"
],
"The sun": [
"Die Sonne",
"El sol",
"Le soleil",
"Słońce",
"O sol",
"Солнце",
"Solen"
],
"Crosses the sky with the day, where the landscape has a travelling sun": [
"Zieht im Lauf des Tages über den Himmel, in Landschaften mit wandernder Sonne",
"Cruza el cielo durante el día, en los paisajes con sol en movimiento",
"Traverse le ciel au fil du jour, dans les paysages au soleil mobile",
"Wędruje po niebie w ciągu dnia, w krajobrazach z ruchomym słońcem",
"Atravessa o céu ao longo do dia, nas paisagens com sol em movimento",
"Движется по небу в течение дня в пейзажах с движущимся солнцем",
"Går över himlen under dagen, i landskap som har en vandrande sol"
],
"The real moon": [
"Der echte Mond",
"La luna real",
"La vraie lune",
"Prawdziwy księżyc",
"A lua real",
"Настоящая луна",
"Riktig måne"
],
"In your landscape when it is up where you live, with tonight's shape": [
"In deiner Landschaft, wenn er bei dir am Himmel steht, mit der Form von heute",
"En tu paisaje cuando está en el cielo donde vives, con la forma de esta noche",
"Dans votre paysage quand elle est levée chez vous, avec sa forme de ce soir",
"W krajobrazie, gdy świeci tam, gdzie mieszkasz, w dzisiejszym kształcie",
"Na sua paisagem quando está no céu onde você mora, com a forma desta noite",
"В пейзаже, когда она взошла там, где вы живёте, в сегодняшней фазе",
"Syns i landskapet när den är uppe där du bor, med samma form som på riktigt"
],
"Bigger when it is close to the Earth, and red on nights with a total eclipse you can see.": [
"Größer, wenn er der Erde nah ist, und rot in Nächten mit einer sichtbaren totalen Mondfinsternis.",
"Más grande cuando está cerca de la Tierra, y roja las noches con un eclipse total visible.",
"Plus grande quand elle est proche de la Terre, et rouge les nuits d'éclipse totale visible.",
"Większy, gdy jest blisko Ziemi, i czerwony w noce z widocznym całkowitym zaćmieniem.",
"Maior quando está perto da Terra, e vermelha nas noites com eclipse total visível.",
"Больше, когда она близко к Земле, и красная в ночи видимого полного затмения.",
"Större när den är nära jorden, och röd de nätter du kan se en total månförmörkelse."
],
"Off: the landscapes are shown without a moon. Fjord and Winter Lake have northern lights instead.": [
"Aus: Die Landschaften werden ohne Mond gezeigt. Fjord und Winter Lake haben stattdessen Nordlichter.",
"No: los paisajes se muestran sin luna. Fjord y Winter Lake tienen auroras en su lugar.",
"Désactivé : les paysages sont montrés sans lune. Fjord et Winter Lake ont des aurores boréales à la place.",
"Wył.: krajobrazy bez księżyca. Fjord i Winter Lake mają zamiast niego zorzę polarną.",
"Desligado: as paisagens aparecem sem lua. Fjord e Winter Lake têm aurora boreal no lugar.",
"Выкл.: пейзажи без луны. В Fjord и Winter Lake вместо неё северное сияние.",
"Av: landskapen visas utan måne. Fjord och Winter Lake har norrsken i stället."
],
"New landscape every day": [
"Jeden Tag eine neue Landschaft",
"Un paisaje nuevo cada día",
"Un nouveau paysage chaque jour",
"Nowy krajobraz każdego dnia",
"Uma nova paisagem a cada dia",
"Новый пейзаж каждый день",
"Nytt landskap varje dag"
],
"Picks one of yours each morning": [
"Wählt jeden Morgen eine von deinen",
"Elige uno de los tuyos cada mañana",
"Choisit l'un des vôtres chaque matin",
"Co rano wybiera jeden z Twoich",
"Escolhe uma das suas a cada manhã",
"Каждое утро выбирает один из ваших",
"Väljer ett av dina landskap varje morgon"
],
"Different on each screen": [
"Auf jedem Bildschirm ein anderes",
"Uno distinto en cada pantalla",
"Un thème différent sur chaque écran",
"Inny na każdym ekranie",
"Um diferente em cada tela",
"На каждом экране своя",
"Olika på varje skärm"
],
"Off: the same one on all screens": [
"Aus: dasselbe auf allen Bildschirmen",
"Desactivado: el mismo en todas las pantallas",
"Désactivé : le même sur tous les écrans",
"Wyłączone: ten sam na wszystkich ekranach",
"Desligado: o mesmo em todas as telas",
"Выкл.: одна и та же на всех экранах",
"Av: samma på alla skärmar"
],
"Picture size": [
"Bildgröße",
"Tamaño de imagen",
"Taille des images",
"Rozmiar obrazów",
"Tamanho da imagem",
"Размер изображений",
"Bildstorlek"
],
"Same as your screens is sharpest and lightest": [
"Wie deine Bildschirme ist am schärfsten und leichtesten",
"Igual que tus pantallas es lo más nítido y ligero",
"Comme tes écrans, c'est le plus net et le plus léger",
"Jak twoje ekrany – najostrzej i najlżej",
"Igual às suas telas é o mais nítido e leve",
"Как ваши экраны – чётче и легче всего",
"Samma storlek som skärmarna är skarpast och lättast"
],
"Same as my screens": [
"Wie meine Bildschirme",
"Igual que mis pantallas",
"Comme mes écrans",
"Jak moje ekrany",
"Igual às minhas telas",
"Как мои экраны",
"Samma som skärmarna"
],
"As big as they come": [
"So groß wie möglich",
"Lo más grande posible",
"La plus grande possible",
"Największy możliwy",
"O maior possível",
"Максимальный",
"Största möjliga"
],
"Lock screen": [
"Sperrbildschirm",
"Pantalla de bloqueo",
"Écran de verrouillage",
"Ekran blokady",
"Tela de bloqueio",
"Экран блокировки",
"Låsskärm"
],
"Follows your wallpaper automatically": [
"Folgt deinem Hintergrund automatisch",
"Sigue tu fondo automáticamente",
"Suit ton fond d'écran automatiquement",
"Automatycznie podąża za tapetą",
"Segue seu papel de parede automaticamente",
"Автоматически следует за обоями",
"Följer din bakgrund automatiskt"
],
"Leave a screen alone": [
"Einen Bildschirm in Ruhe lassen",
"Dejar una pantalla en paz",
"Laisser un écran tranquille",
"Zostaw ekran w spokoju",
"Deixar um ecrã em paz",
"Не трогать экран",
"Lämna en skärm orörd"
],
"On: this screen keeps its own wallpaper. Off: it follows the sun.": [
"An: Dieser Bildschirm behält seinen eigenen Hintergrund. Aus: Er folgt der Sonne.",
"Activado: esta pantalla conserva su propio fondo. Desactivado: sigue al sol.",
"Activé : cet écran garde son propre fond. Désactivé : il suit le soleil.",
"Włączone: ten ekran zachowuje własną tapetę. Wyłączone: podąża za słońcem.",
"Ligado: este ecrã mantém o seu próprio fundo. Desligado: segue o sol.",
"Вкл.: экран сохраняет свои обои. Выкл.: он следует за солнцем.",
"På: skärmen behåller sin egen bakgrund. Av: den följer solen."
],
"Icon in the menu bar": [
"Symbol in der Menüleiste",
"Icono en la barra de menús",
"Icône dans la barre des menus",
"Ikona na pasku menu",
"Ícone na barra de menus",
"Значок в строке меню",
"Ikon i menyraden"
],
"Without it, open Dayscape from Applications": [
"Ohne sie öffnest du Dayscape über „Programme“",
"Sin él, abre Dayscape desde Aplicaciones",
"Sans elle, ouvrez Dayscape depuis Applications",
"Bez niej otwieraj Dayscape z Aplikacji",
"Sem ele, abra o Dayscape em Aplicativos",
"Без него открывайте Dayscape из «Программ»",
"Utan den öppnar du Dayscape från Program"
],
"Appearance": [
"Aussehen",
"Apariencia",
"Apparence",
"Wygląd",
"Aparência",
"Внешний вид",
"Utseende"
],
"Dark mode": [
"Dunkelmodus",
"Modo oscuro",
"Mode sombre",
"Tryb ciemny",
"Modo escuro",
"Тёмный режим",
"Mörkt läge"
],
"How this window looks. Follow the device: dark when the rest of your computer is dark": [
"So sieht dieses Fenster aus. Wie das Gerät: dunkel, wenn der Rest deines Computers dunkel ist",
"El aspecto de esta ventana. Como el dispositivo: oscura cuando el resto del ordenador está oscuro",
"L'aspect de cette fenêtre. Comme l'appareil : sombre quand le reste de l'ordinateur est sombre",
"Wygląd tego okna. Jak na urządzeniu: ciemne, gdy reszta komputera jest ciemna",
"O aspecto desta janela. Como no dispositivo: escura quando o resto do computador está escuro",
"Вид этого окна. Как на устройстве: тёмное, когда остальная система тёмная",
"Hur fönstret ser ut. Följ enheten: mörkt när resten av datorn är mörk"
],
"Follow the device": [
"Wie das Gerät",
"Como el dispositivo",
"Comme l'appareil",
"Jak na urządzeniu",
"Como no dispositivo",
"Как на устройстве",
"Följ enheten"
],
"Language": [
"Sprache",
"Idioma",
"Langue",
"Język",
"Idioma",
"Язык",
"Språk"
],
"The language of this app and its icon": [
"Die Sprache der App und ihres Symbols",
"El idioma de la app y de su icono",
"La langue de l'app et de son icône",
"Język aplikacji i jej ikony",
"O idioma do app e do ícone",
"Язык приложения и его значка",
"Språket i appen och ikonen"
],
"Space used": [
"Belegter Speicher",
"Espacio usado",
"Espace utilisé",
"Zajęte miejsce",
"Espaço usado",
"Занято места",
"Använt utrymme"
],
"Right-click a landscape to remove it": [
"Rechtsklick auf eine Landschaft, um sie zu entfernen",
"Haz clic derecho en un paisaje para quitarlo",
"Clic droit sur un paysage pour le supprimer",
"Kliknij krajobraz prawym przyciskiem, by go usunąć",
"Clique com o botão direito em uma paisagem para removê-la",
"Нажмите на пейзаж правой кнопкой, чтобы удалить",
"Högerklicka på ett landskap för att ta bort det"
],
"Update to {}": [
"Auf {} aktualisieren",
"Actualizar a {}",
"Mettre à jour vers {}",
"Zaktualizuj do {}",
"Atualizar para {}",
"Обновить до {}",
"Uppdatera till {}"
],
"Check for updates": [
"Nach Updates suchen",
"Buscar actualizaciones",
"Rechercher des mises à jour",
"Sprawdź aktualizacje",
"Procurar atualizações",
"Проверить обновления",
"Sök efter uppdatering"
],
"Feedback": [
"Feedback",
"Comentarios",
"Votre avis",
"Opinie",
"Feedback",
"Отзыв",
"Feedback"
],
"What is good, what is wrong, or what do you miss?": [
"Was ist gut, was stimmt nicht oder was fehlt dir?",
"¿Qué está bien, qué falla o qué echas de menos?",
"Qu’est-ce qui va, qu’est-ce qui ne va pas, que manque-t-il ?",
"Co jest dobre, co nie działa, czego brakuje?",
"O que está bom, o que está errado ou o que falta?",
"Что хорошо, что не так или чего не хватает?",
"Vad är bra, vad är fel, eller vad saknar du?"
],
"Write": [
"Schreiben",
"Escribir",
"Écrire",
"Napisz",
"Escrever",
"Написать",
"Skriv"
],
"Removes Dayscape, its themes and settings, and gives you your old wallpaper back": [
"Entfernt Dayscape, seine Designs und Einstellungen und stellt deinen alten Hintergrund wieder her",
"Quita Dayscape, sus temas y ajustes, y te devuelve tu fondo anterior",
"Supprime Dayscape, ses thèmes et réglages, et remet votre ancien fond d'écran",
"Usuwa Dayscape, jego motywy i ustawienia oraz przywraca poprzednią tapetę",
"Remove o Dayscape, seus temas e ajustes, e devolve seu papel de parede antigo",
"Удаляет Dayscape, его темы и настройки и возвращает прежние обои",
"Tar bort Dayscape, dess teman och inställningar och ger dig din gamla bakgrund"
],
"{} themes · {}": [
"{} Themen · {}",
"{} temas · {}",
"{} thèmes · {}",
"Motywy: {} · {}",
"{} temas · {}",
"Тем: {} · {}",
"{} teman · {}"
],
"macOS didn't allow it. Move Dayscape to Applications and try again.": [
"macOS hat es nicht erlaubt. Bewege Dayscape in „Programme“ und versuche es erneut.",
"macOS no lo permitió. Mueve Dayscape a Aplicaciones e inténtalo de nuevo.",
"macOS ne l'a pas autorisé. Placez Dayscape dans Applications et réessayez.",
"macOS na to nie pozwolił. Przenieś Dayscape do Aplikacji i spróbuj ponownie.",
"O macOS não permitiu. Mova o Dayscape para Aplicativos e tente de novo.",
"macOS не разрешила. Переместите Dayscape в «Программы» и попробуйте ещё раз.",
"macOS tillät det inte. Flytta Dayscape till Program och försök igen."
],
"Thank you! Your feedback has been sent": [
"Danke! Dein Feedback wurde gesendet",
"¡Gracias! Tu comentario se ha enviado",
"Merci ! Votre avis a été envoyé",
"Dziękujemy! Opinia została wysłana",
"Obrigado! Seu feedback foi enviado",
"Спасибо! Ваш отзыв отправлен",
"Tack! Din feedback är skickad"
],
"Email or Discord, if you want an answer (optional)": [
"E-Mail oder Discord, wenn du eine Antwort möchtest (optional)",
"Correo o Discord, si quieres respuesta (opcional)",
"E-mail ou Discord, pour une réponse (facultatif)",
"E-mail lub Discord, jeśli chcesz odpowiedzi (opcjonalnie)",
"E-mail ou Discord, se quiser resposta (opcional)",
"Почта или Discord, если нужен ответ (необязательно)",
"Mejl eller Discord, om du vill ha svar (frivilligt)"
],
"Also sent: {}": [
"Wird mitgesendet: {}",
"También se envía: {}",
"Envoyé aussi : {}",
"Wysyłane także: {}",
"Também enviado: {}",
"Также отправляется: {}",
"Skickas med: {}"
],
"Couldn't send – check your internet connection": [
"Senden fehlgeschlagen – Internet prüfen",
"No se pudo enviar: revisa internet",
"Envoi impossible – vérifiez internet",
"Nie udało się wysłać – sprawdź internet",
"Não foi possível enviar – verifique a internet",
"Не удалось отправить – проверьте интернет",
"Kunde inte skicka – kontrollera internet"
],
"Send": [
"Senden",
"Enviar",
"Envoyer",
"Wyślij",
"Enviar",
"Отправить",
"Skicka"
],
"Your own pictures": [
"Deine eigenen Bilder",
"Tus propias imágenes",
"Vos propres images",
"Twoje własne zdjęcia",
"Suas próprias imagens",
"Ваши изображения",
"Dina egna bilder"
],
"Name": [
"Name",
"Nombre",
"Nom",
"Nazwa",
"Nome",
"Название",
"Namn"
],
"Type when each picture comes on, for example 07:30": [
"Gib an, wann jedes Bild erscheint, zum Beispiel 07:30",
"Escribe cuándo aparece cada imagen, por ejemplo 07:30",
"Indiquez quand chaque image apparaît, par exemple 07:30",
"Wpisz, kiedy ma się pojawić każde zdjęcie, na przykład 07:30",
"Digite quando cada imagem aparece, por exemplo 07:30",
"Укажите, когда показывать каждое изображение, например 07:30",
"Skriv när varje bild ska visas, till exempel 07:30"
],
"Drag the pictures into the order you want, from sunrise to night": [
"Ziehe die Bilder in die gewünschte Reihenfolge, von Sonnenaufgang bis Nacht",
"Arrastra las imágenes en el orden que quieras, del amanecer a la noche",
"Glissez les images dans l’ordre voulu, du lever du soleil à la nuit",
"Przeciągnij zdjęcia w wybranej kolejności, od wschodu do nocy",
"Arraste as imagens para a ordem desejada, do amanhecer à noite",
"Расположите изображения в нужном порядке, от восхода до ночи",
"Dra bilderna i den ordning du vill ha, från soluppgång till natt"
],
"Sunrise": [
"Sonnenaufgang",
"Amanecer",
"Lever du soleil",
"Wschód słońca",
"Nascer do sol",
"Восход",
"Soluppgång"
],
"Sunset": [
"Sonnenuntergang",
"Atardecer",
"Coucher du soleil",
"Zachód słońca",
"Pôr do sol",
"Закат",
"Solnedgång"
],
"Leave this picture out": [
"Dieses Bild weglassen",
"No incluir esta imagen",
"Ne pas inclure cette image",
"Pomiń ten obraz",
"Não incluir esta imagem",
"Не использовать это изображение",
"Hoppa över den här bilden"
],
"My own times": [
"Eigene Zeiten",
"Mis horarios",
"Mes horaires",
"Własne godziny",
"Meus horários",
"Своё время",
"Egna tider"
],
"You choose when each picture comes on": [
"Du bestimmst, wann jedes Bild erscheint",
"Tú eliges cuándo aparece cada imagen",
"Vous choisissez quand chaque image apparaît",
"Ty wybierasz, kiedy pojawi się każde zdjęcie",
"Você escolhe quando cada imagem aparece",
"Вы сами выбираете, когда показывать каждое изображение",
"Du väljer när varje bild ska visas"
],
"Each picture needs its own time, for example 07:30": [
"Jedes Bild braucht eine eigene Zeit, zum Beispiel 07:30",
"Cada imagen necesita su propia hora, por ejemplo 07:30",
"Chaque image a besoin de sa propre heure, par exemple 07:30",
"Każde zdjęcie potrzebuje własnej godziny, na przykład 07:30",
"Cada imagem precisa de um horário próprio, por exemplo 07:30",
"Каждому изображению нужно своё время, например 07:30",
"Varje bild behöver en egen tid, till exempel 07:30"
],
"Create theme": [
"Design erstellen",
"Crear tema",
"Créer le thème",
"Utwórz motyw",
"Criar tema",
"Создать тему",
"Skapa tema"
],
"My pictures": [
"Meine Bilder",
"Mis imágenes",
"Mes images",
"Moje zdjęcia",
"Minhas imagens",
"Мои изображения",
"Mina bilder"
]
}
"""#
