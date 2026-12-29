using System;

sealed partial class Locale
{
    static readonly Locale[] ExtendedLocales =
    {
        // 6: Spanish (es)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Clic: menú · Doble clic: panel",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Escenario 3D",
            StageDragHint = "Arrastra · 2× reinicia",
            HotkeyHint = "←/→ mascota · 1–6 pestañas · Espacio manotazo · B huesos",
            TabLook = "Mascotas",
            TabCursor = "Cursor",
            TabActions = "Acciones",
            TabSettings = "Ajustes",
            TabTools = "Útiles",
            TabSupport = "Apoyo",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (Internacional)",
            DonateCopyAll = "Copiar todo",
            DonateCopied = "Copiado",
            DonateClickHint = "Haz clic en cualquier fila para copiar el valor exacto al portapapeles.",
            DonateQrTitle = "VietQR (Vietnam)",
            DonateQrDesc = "Escanea con cualquier app bancaria de Vietnam para transferir al instante 24/7.",
            DonateCopyAcct = "Copiar cuenta",
            DonateSaveQr = "Guardar QR…",
            DonateDirectNote = "Transferencia directa a NGUYEN DUC QUI (VietinBank) · Sin comisiones de plataforma.",
            ToolsCapSection = "Captura de pantalla, Dibujo vectorial, Fijar y Compartir",
            ToolsProdSection = "Productividad en 1 segundo y Presentación",
            ToolsCompSection = "Compañero inteligente y .petpack",
            ToolsHotkeyHint = "Alt + tecla",
            ToolSnip = "Captura",
            ToolPin = "Fijar",
            ToolHistory = "Historial",
            ToolGif = "Grabar GIF",
            ToolCaptureWithPet = "Incluir mascota al capturar",
            ToolDropShelf = "Cesta de archivos",
            ToolOcr = "OCR",
            ToolColor = "Color",
            ToolRuler = "Regla",
            ToolClip = "Portapap.",
            ToolLiveDraw = "Dibujo vivo",
            ToolSpotlight = "Foco",
            ToolMagnifier = "Lupa",
            ToolPresHud = "HUD Teclas/Clic",
            ToolStickyNote = "Nota",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Grupo de mascotas",
            ToolMusicDance = "Baile musical",
            ToolEyeRest = "Descanso 20m",
            ToolHydration = "Beber agua",
            ToolContextAware = "Contexto IDE/Bat.",
            ToolExportPack = "Exportar .petpack…",
            ToolImportPack = "Importar .petpack…",
            TrayQuickSnip = "Captura",
            TrayQuickPin = "Fijar",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Nota",
            CoatSection = "Elegir personaje 3D (42)",
            RandomCoat = "Aleatorio",
            SizeSection = "Tamaño de mascota",
            PowerSection = "Poderes GPU de superhéroe",
            IdleToySection = "Juguete en reposo",
            ThemeSection = "Tema del estudio",
            ActionTabBasic = "Clásicas (16)",
            ActionTabAdvanced = "Avanzadas 3D (12)",
            ActionTabTriggers = "Reacciones (9)",
            BongoOnTypeLabel = "Teclea contigo al escribir",
            BlockedByTyping = "Desactivado mientras teclea contigo", BlockedByHiddenPet = "La mascota está oculta",
            LookPatternLabel = "Patrón",
            LookFurLabel = "Pelaje",
            LookMarkLabel = "Marcas",
            LookEyeLabel = "Ojos",
            LookResetBtn = "Restaurar",
            ReactionsResetBtn = "Activar todo",
            ShowcaseBtn = "Exhibición",
            SafeClearanceLabel = "Despejar punto de clic",
            MarkerStyleLabel = "Marcador:",
            SettingsPageGeneral = "General",
            SettingsPageHotkeys = "Atajos",
            SettingsPageLanguages = "Idioma",
            LangSearchPlaceholder = "Buscar idioma (Việt, 日本語, es…)",
            LangSearchNoResult = "No se encontraron idiomas",
            LangSearchClear = "Limpiar",
            LangPickerHint = "Buscar entre 20 idiomas…",
            HotkeyZoomLabel = "Zoom de lupa / tamaño de foco",
            ToggleHotkeyLabel = "Pausar / reanudar",
            HotkeyRecordPrompt = "Pulsa teclas… (Esc)",
            HotkeyConflictMsg = "Este atajo ya está en uso. Elige otro con Ctrl o Alt.",
            DropPackOverlay = "Suelta el archivo .petpack para importar",
            CursorSection = "Objetos exclusivos y juguetes",
            CursorSafeNote = "Cambio al instante · Se restaura al salir",
            CursorImport = "Importar cursor personalizado (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Importar (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Avanzado (Hotspot / .ani / .gif)…",
            FullCursorPackLabel = "Paquete completo de Windows (Cargando / Enlace / Desplazar)",
            SignatureAutoTitle = "Usar objeto propio de cada mascota",
            SignatureAutoBadge = "Auto",
            LaserTrailLabel = "Estela láser",
            ToyReactionLabel = "Reacción al juguete",
            CursorDialogTitle = "Elegir cursor personalizado (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Editor de cursores y punto activo (Hotspot)",
            CursorEditorPickBtn = "Elegir (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Autogenerar el resto desde el cursor principal",
            CursorEditorClearRole = "Quitar rol",
            CursorEditorResetAll = "Restablecer todo",
            CursorEditorHotspotAuto = "Auto",
            CursorEditorHotspotHint = "Haz clic o arrastra en la cuadrícula 6× para fijar el píxel exacto de clic.",
            CursorEditorApply = "Aplicar",
            CursorEditorCancel = "Cancelar",
            CursorEditorAutoDesc = "Generado automáticamente (sin archivo propio)",
            CursorEditorErrSize = "El archivo de cursor supera el límite de 4 MB.",
            CursorEditorErrDecode = "No se pudo decodificar el archivo de cursor o imagen.",
            CursorRoleNames = new[] { "Normal", "En fondo", "Ocupado", "Enlace", "Texto", "Desplazar" },
            CursorOnlyBtn = "Solo cursor",
            CursorOnlyShowBtn = "Mostrar mascota",
            CursorOnlyToggle = "Ocultar mascota y mantener el cursor",
            CursorOnlyNote = "Mascota oculta · cursor activo",
            ThrowYarnBtn = "Lanzar ovillo",
            PutYarnBtn = "Guardar ovillo",
            ShowBonesChip = "Huesos 3D",
            MenuOpen = "Abrir estudio",
            MenuCharacters = "Personajes 3D",
            MenuFishCursor = "Cursor de pez",
            MenuCursorOnly = "Ocultar mascota (solo cursor)",
            MenuThrowYarn = "Lanzar ovillo de lana",
            MenuPutYarn = "Guardar ovillo de lana",
            MenuPause = "Pausar todo",
            MenuQuit = "Salir de MyCursorPet 3D",
            MenuStateOn = "Activado",
            MenuStateOff = "Desactivado",
            MenuCustomizeBtn = "Abrir estudio",
            VolumeSection = "Volumen de efectos",
            SoundToggleLabel = "Efectos de sonido",
            OpacitySection = "Opacidad de mascota",
            YarnLabel = "Ovillo al arrastrar",
            CaptureHideLabel = "Ocultar al capturar",
            HideTypingLabel = "Atenuar al escribir",
            HideFullscreenLabel = "Ocultar en pantalla completa",
            ShrinkMenuLabel = "Encoger cerca de menús",
            AllowSleepLabel = "Dormitar en reposo",
            AvoidTextLabel = "Evitar tapar texto",
            FindSpaceLabel = "Buscar espacio libre",
            ReactSystemLabel = "Reacciones del sistema",
            StartLoginLabel = "Iniciar con Windows",
            LanguageSection = "Idioma de la interfaz",
            Pause = "Pausar",
            Resume = "Reanudar",
            Quit = "Salir",
            Mute = "Silencio",
            Timeout = "Tiempo de inicio agotado",
            RunningNote = "3D en vivo VSync · GPU D3D11",
            PausedNote = "En pausa",
            GroupNames = new[] { "Gatos (8)", "Chiikawa (8)", "Mascotas (8)", "Héroes (12)", "Salvajes (6)" },
            GroupShortNames = new[] { "Gatos", "Chiikawa", "Mascotas", "Héroes", "Salvajes" },
            Coats = new[]
            {
                "Gato Negro", "Atigrado Naranja", "Blanco · Corazón", "Tricolor", "Atigrado Plata", "Atigrado Pardo", "Siamés", "Gato Navideño",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Rayo)", "Emberfox (Fuego)", "Frostbun (Hielo)", "Bouldor (Sismo)", "Duskclaw (Sombra)", "Novahound (Estrellas)",
                "Zorro Rojo", "Panda Rojo", "Cangrejo Coral", "Golden Retriever", "Capibara Zen", "Pingüino Emperador",
                "Tideguin (Agua)", "Bloompan (Flora)", "Galewolf (Viento)", "Solalion (Sol)", "Pulsechip (Sonido)", "Prismbara (Cristal)"
            },
            Cursors = new[]
            {
                "Predeterminado", "Punto láser", "Pez seco", "Ovillo de lana", "Pluma juguete", "Ratón de tela", "Punto mini", "Imagen propia",
                "Objeto propio", "Espada guerrera", "Libro antiguo", "Durazno rosa", "Zanahoria", "Huella"
            },
            PropNames = new[]
            {
                "Pez seco", "Bastón dulce", "Sasumata rosa", "Sasumata azul", "Báculo de Usagi",
                "Durazno rosa", "Espada guerrera", "Bebida espumosa", "Tazón de ramen", "Libro antiguo",
                "Zanahoria llave", "Pelota de tenis", "Hueso grande", "Cojín corazón", "Pollo asado",
                "Bellota", "Batidor", "Semilla girasol",
                "Rayo eléctrico", "Orbe de fuego", "Cristal de hielo", "Martillo sísmico", "Máscara sombría", "Varita estelar",
                "Baya silvestre", "Brote de bambú", "Concha perlada", "Disco volador", "Yuzu dorado", "Sardina plateada",
                "Tridente marino", "Abanico floral", "Shuriken ciclón", "Escudo solar", "Micrófono sónico", "Cristal prisma"
            },
            PowerNames = new[] { "Auto", "No", "Rayo", "Fuego", "Hielo", "Sismo", "Sombra", "Estrellas", "Agua", "Flora", "Viento", "Sol", "Sonido", "Cristal" },
            IdleToyNames = new[] { "Ninguno", "Sorpresa", "Ovillo", "Ratón", "Pluma", "Pez" },
            ThemeNames = new[] { "Ámbar cálido", "Lana roja", "Gato dorado" },
            ShadingNames = new[] { "3D Suave", "Plano", "Terciopelo" },
            OutlineNames = new[] { "Auto", "Pegatina", "Fino", "No" },
            CoatVariantNames = new[] { "Original", "Variante 1", "Variante 2" },
            CoatVariantTags = new[] { "Lynx", "Estrella", "Nieve pura", "Van turco", "Patas blan.", "Estrella", "Invierno", "Atardecer", "Luz lunar", "Dorado" },
            ReactionNames = new[] { "Manotazo clic", "Rodar rueda", "Mareo al agitar", "Ovillo arrastre", "Teclas volumen", "Giro ocupado", "Salto y derrape", "Gestos reposo", "Pasos suaves" },
            Sizes = new[] { "Minúsculo", "Pequeño", "Mediano", "Grande", "Extra" },
            StudioActions = new[]
            {
                "Lavarse la cara", "Amasar patitas", "Salto cazador", "Llamada",
                "Manotazo izq.", "Manotazo der.", "Doble manotazo", "Voltereta",
                "Giro alegre", "Caída mareado", "Siesta", "Estirarse",
                "Rascar oreja", "Cazar mariposa", "Jugar juguete", "Susto brinco",
                "Mortal atrás", "Derrape turbo", "Acecho sigiloso", "Perseguir cola",
                "Saludar de pie", "Gran estornudo", "Bostezo y sacudir", "Panza arriba",
                "Baile victoria", "Asomarse", "Patitas bongo", "Golpe maestro"
            },
            QuickChips = new[] { "Lavarse", "Juguete", "3 golpes", "Huesos" }
        },
        // 7: French (fr)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Clic: menu · Double-clic: studio",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Scène 3D en direct",
            StageDragHint = "Glisser · Double-clic réinit.",
            HotkeyHint = "←/→ animal · 1–6 onglets · Espace patte · B os",
            TabLook = "Animaux",
            TabCursor = "Curseur",
            TabActions = "Actions",
            TabSettings = "Réglages",
            TabTools = "Outils",
            TabSupport = "Soutien",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (International)",
            DonateCopyAll = "Tout copier",
            DonateCopied = "Copié",
            DonateClickHint = "Cliquez sur une ligne pour copier exactement la valeur dans le presse-papiers.",
            DonateQrTitle = "VietQR (Vietnam)",
            DonateQrDesc = "Scannez avec une appli bancaire vietnamienne pour un virement instantané 24h/24.",
            DonateCopyAcct = "Copier RIB",
            DonateSaveQr = "Enreg. QR…",
            DonateDirectNote = "Virement direct vers NGUYEN DUC QUI (VietinBank) · Sans commission de plateforme.",
            ToolsCapSection = "Capture d'écran, Dessin vectoriel, Épingler et Partager",
            ToolsProdSection = "Productivité express et Présentation",
            ToolsCompSection = "Compagnon malin et .petpack",
            ToolsHotkeyHint = "Alt + touche",
            ToolSnip = "Capture",
            ToolPin = "Épingler",
            ToolHistory = "Historique",
            ToolGif = "Capt. GIF",
            ToolCaptureWithPet = "Inclure l'animal en capture",
            ToolDropShelf = "Panier de dépôt",
            ToolOcr = "OCR",
            ToolColor = "Pipette",
            ToolRuler = "Règle",
            ToolClip = "Presse-p.",
            ToolLiveDraw = "Dessin direct",
            ToolSpotlight = "Projecteur",
            ToolMagnifier = "Loupe",
            ToolPresHud = "HUD Touches",
            ToolStickyNote = "Post-it",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Équipe d'animaux",
            ToolMusicDance = "Danse musicale",
            ToolEyeRest = "Pause yeux 20m",
            ToolHydration = "Rappel eau",
            ToolContextAware = "Contexte IDE/Bat.",
            ToolExportPack = "Exporter .petpack…",
            ToolImportPack = "Importer .petpack…",
            TrayQuickSnip = "Capture",
            TrayQuickPin = "Épingler",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Note",
            CoatSection = "Choisir un personnage 3D (42)",
            RandomCoat = "Aléatoire",
            SizeSection = "Taille du compagnon",
            PowerSection = "Super-pouvoirs GPU",
            IdleToySection = "Jouet en autonomie",
            ThemeSection = "Thème du studio",
            ActionTabBasic = "Classiques (16)",
            ActionTabAdvanced = "Avancées 3D (12)",
            ActionTabTriggers = "Déclencheurs (9)",
            BongoOnTypeLabel = "Tape au clavier avec vous",
            BlockedByTyping = "Désactivé pendant la frappe synchronisée", BlockedByHiddenPet = "L'animal est masqué",
            LookPatternLabel = "Motif",
            LookFurLabel = "Pelage",
            LookMarkLabel = "Marques",
            LookEyeLabel = "Yeux",
            LookResetBtn = "Origine",
            ReactionsResetBtn = "Tout activer",
            ShowcaseBtn = "Démo",
            SafeClearanceLabel = "Dégager le point de clic",
            MarkerStyleLabel = "Repère :",
            SettingsPageGeneral = "Général",
            SettingsPageHotkeys = "Raccourcis",
            SettingsPageLanguages = "Langue",
            LangSearchPlaceholder = "Rechercher une langue (Việt, 日本語, fr…)",
            LangSearchNoResult = "Aucune langue trouvée",
            LangSearchClear = "Effacer",
            LangPickerHint = "Parcourir 20 langues…",
            HotkeyZoomLabel = "Zoom loupe / taille projecteur",
            ToggleHotkeyLabel = "Pause / reprendre",
            HotkeyRecordPrompt = "Appuyez… (Échap)",
            HotkeyConflictMsg = "Ce raccourci est déjà utilisé. Choisissez-en un autre avec Ctrl ou Alt.",
            DropPackOverlay = "Déposez le fichier .petpack pour importer",
            CursorSection = "Accessoires signatures et jouets",
            CursorSafeNote = "Changement immédiat · Restauré à la sortie",
            CursorImport = "Importer un curseur personnalisé (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Importer (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Avancé (Point chaud / .ani / .gif)…",
            FullCursorPackLabel = "Pack complet Windows (Chargement / Lien / Défilement)",
            SignatureAutoTitle = "Suivre l'objet signature de l'animal",
            SignatureAutoBadge = "Auto",
            LaserTrailLabel = "Traînée laser",
            ToyReactionLabel = "Réaction jouet",
            CursorDialogTitle = "Choisir un curseur (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Éditeur de curseurs et point chaud (Hotspot)",
            CursorEditorPickBtn = "Choisir (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Générer les autres rôles depuis le principal",
            CursorEditorClearRole = "Vider ce rôle",
            CursorEditorResetAll = "Tout réinit.",
            CursorEditorHotspotAuto = "Auto",
            CursorEditorHotspotHint = "Cliquez ou glissez sur la grille zoomée 6× pour définir le pixel exact de clic.",
            CursorEditorApply = "Appliquer",
            CursorEditorCancel = "Annuler",
            CursorEditorAutoDesc = "Généré automatiquement (aucun fichier défini)",
            CursorEditorErrSize = "Le fichier curseur dépasse la limite de 4 Mo.",
            CursorEditorErrDecode = "Impossible de décoder le fichier curseur ou image.",
            CursorRoleNames = new[] { "Normal", "Arrière-plan", "Occupé", "Lien", "Texte", "Défilement" },
            CursorOnlyBtn = "Curseur seul",
            CursorOnlyShowBtn = "Afficher animal",
            CursorOnlyToggle = "Masquer l'animal, garder le curseur",
            CursorOnlyNote = "Animal masqué · curseur actif",
            ThrowYarnBtn = "Lancer pelote",
            PutYarnBtn = "Ranger pelote",
            ShowBonesChip = "Os 3D",
            MenuOpen = "Ouvrir le studio",
            MenuCharacters = "Personnages 3D",
            MenuFishCursor = "Curseur poisson",
            MenuCursorOnly = "Masquer l'animal (curseur seul)",
            MenuThrowYarn = "Lancer une pelote de laine",
            MenuPutYarn = "Ranger la pelote de laine",
            MenuPause = "Tout mettre en pause",
            MenuQuit = "Quitter MyCursorPet 3D",
            MenuStateOn = "Activé",
            MenuStateOff = "Désactivé",
            MenuCustomizeBtn = "Ouvrir le studio",
            VolumeSection = "Volume sonore",
            SoundToggleLabel = "Effets sonores",
            OpacitySection = "Opacité de l'animal",
            YarnLabel = "Pelote au glisser",
            CaptureHideLabel = "Masquer en capture",
            HideTypingLabel = "Estomper en tapant",
            HideFullscreenLabel = "Masquer en plein écran",
            ShrinkMenuLabel = "Réduire près des menus",
            AllowSleepLabel = "Sieste si inactif",
            AvoidTextLabel = "Éviter le texte",
            FindSpaceLabel = "Rester en zone libre",
            ReactSystemLabel = "Réactions système",
            StartLoginLabel = "Lancer avec Windows",
            LanguageSection = "Langue de l'interface",
            Pause = "Pause",
            Resume = "Reprendre",
            Quit = "Quitter",
            Mute = "Muet",
            Timeout = "Délai de démarrage dépassé",
            RunningNote = "3D temps réel VSync · GPU D3D11",
            PausedNote = "En pause",
            GroupNames = new[] { "Chats (8)", "Chiikawa (8)", "Comme des Bêtes (8)", "Héros (12)", "Sauvages (6)" },
            GroupShortNames = new[] { "Chats", "Chiikawa", "Bêtes", "Héros", "Sauvages" },
            Coats = new[]
            {
                "Chat Noir", "Roux Tigré", "Blanc · Cœur", "Calico", "Tigré Argent", "Tigré Gris", "Siamois", "Chat de Noël",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Foudre)", "Emberfox (Feu)", "Frostbun (Glace)", "Bouldor (Séisme)", "Duskclaw (Ombre)", "Novahound (Étoiles)",
                "Renard Roux", "Panda Roux", "Crabe Corail", "Golden Retriever", "Capybara Zen", "Manchot Empereur",
                "Tideguin (Eau)", "Bloompan (Flore)", "Galewolf (Vent)", "Solalion (Soleil)", "Pulsechip (Son)", "Prismbara (Cristal)"
            },
            Cursors = new[]
            {
                "Système", "Point laser", "Poisson séché", "Pelote laine", "Plume jouet", "Souris tissu", "Mini point", "Image perso",
                "Objet signature", "Épée guerrière", "Vieux livre", "Pêche rose", "Carotte", "Empreinte"
            },
            PropNames = new[]
            {
                "Poisson séché", "Sucre d'orge", "Sasumata rose", "Sasumata bleu", "Bâton d'Usagi",
                "Pêche rose", "Épée guerrière", "Boisson mousse", "Bol de ramen", "Vieux livre",
                "Carotte-clé", "Balle de tennis", "Gros os", "Coussin cœur", "Poulet rôti",
                "Gland", "Fouet cuisine", "Graine tournesol",
                "Éclair foudre", "Orbe de feu", "Cristal glacé", "Marteau séisme", "Masque d'ombre", "Baguette astrale",
                "Baie des bois", "Pousse bambou", "Coquille perle", "Frisbee", "Yuzu doré", "Sardine argent",
                "Trident marin", "Éventail sakura", "Shuriken vent", "Bouclier solaire", "Micro sonique", "Cristal prisme"
            },
            PowerNames = new[] { "Auto", "Non", "Foudre", "Feu", "Glace", "Séisme", "Ombre", "Étoiles", "Eau", "Flore", "Vent", "Soleil", "Son", "Cristal" },
            IdleToyNames = new[] { "Aucun", "Surprise", "Pelote", "Souris", "Plume", "Poisson" },
            ThemeNames = new[] { "Ambre chaud", "Laine rouge", "Chat doré" },
            ShadingNames = new[] { "3D Doux", "Plat", "Velours" },
            OutlineNames = new[] { "Auto", "Sticker", "Fin", "Aucun" },
            CoatVariantNames = new[] { "Original", "Variante 1", "Variante 2" },
            CoatVariantTags = new[] { "Lynx", "Étoile", "Neige pure", "Van turc", "Chaussettes", "Étoile", "Hiver", "Crépuscule", "Clair lune", "Doré" },
            ReactionNames = new[] { "Coup de patte", "Roulade molette", "Tournis secousse", "Pelote glissée", "Touches volume", "Tour occupé", "Bond et drift", "Tics inactifs", "Pas feutrés" },
            Sizes = new[] { "Minuscule", "Petit", "Moyen", "Grand", "Très grand" },
            StudioActions = new[]
            {
                "Toilette", "Pétrissage", "Bond chasseur", "Miaulement",
                "Patte gauche", "Patte droite", "Deux pattes", "Roulade",
                "Toupie joyeuse", "Chute étourdie", "Petite sieste", "Étirement",
                "Gratte-oreille", "Chasse papillon", "Jouer jouet", "Sursaut",
                "Salto arrière", "Drift turbo", "Affût furtif", "Chasse queue",
                "Coucou debout", "Gros éternuement", "Grand bâillement", "Ventre en l'air",
                "Danse victoire", "Coup d'œil", "Pattes bongo", "Coup signature"
            },
            QuickChips = new[] { "Toilette", "Jouet", "3 coups", "Os 3D" }
        },
        // 8: German (de)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Klick: Menü · Doppelklick: Studio",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Live-3D-Bühne",
            StageDragHint = "Ziehen · Doppelklick Reset",
            HotkeyHint = "←/→ Tier · 1–6 Tabs · Leertaste Pfote · B Knochen",
            TabLook = "Tiere",
            TabCursor = "Cursor",
            TabActions = "Aktionen",
            TabSettings = "Optionen",
            TabTools = "Werkzeug",
            TabSupport = "Spenden",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (International)",
            DonateCopyAll = "Alles kopieren",
            DonateCopied = "Kopiert",
            DonateClickHint = "Auf eine beliebige Zeile klicken, um den Wert exakt zu kopieren.",
            DonateQrTitle = "VietQR (Vietnam)",
            DonateQrDesc = "Mit jeder vietnamesischen Banking-App scannen für Sofortüberweisung 24/7.",
            DonateCopyAcct = "Konto kop.",
            DonateSaveQr = "QR speichern…",
            DonateDirectNote = "Direktüberweisung an NGUYEN DUC QUI (VietinBank) · Ohne Plattformgebühr.",
            ToolsCapSection = "Screenshot, Vektor-Zeichnen, Anheften & Teilen",
            ToolsProdSection = "1-Sekunden-Produktivität & Präsentation",
            ToolsCompSection = "Smarter Begleiter & .petpack",
            ToolsHotkeyHint = "Alt + Taste",
            ToolSnip = "Schnitt",
            ToolPin = "Anheften",
            ToolHistory = "Verlauf",
            ToolGif = "GIF-Aufn.",
            ToolCaptureWithPet = "Tier mit aufnehmen",
            ToolDropShelf = "Datei-Ablage",
            ToolOcr = "OCR",
            ToolColor = "Farbe",
            ToolRuler = "Lineal",
            ToolClip = "Ablage",
            ToolLiveDraw = "Live-Stift",
            ToolSpotlight = "Spotlight",
            ToolMagnifier = "Lupe",
            ToolPresHud = "Tasten-HUD",
            ToolStickyNote = "Notiz",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Begleiter-Trupp",
            ToolMusicDance = "Musik-Tanz",
            ToolEyeRest = "20m Augenpause",
            ToolHydration = "Trink-Alarm",
            ToolContextAware = "IDE/Akku-KI",
            ToolExportPack = ".petpack export…",
            ToolImportPack = ".petpack import…",
            TrayQuickSnip = "Schnitt",
            TrayQuickPin = "Pin",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Notiz",
            CoatSection = "3D-Charakter wählen (42)",
            RandomCoat = "Zufall",
            SizeSection = "Tiergröße",
            PowerSection = "GPU-Superkräfte",
            IdleToySection = "Spielzeug im Leerlauf",
            ThemeSection = "Studio-Farbschema",
            ActionTabBasic = "Klassisch (16)",
            ActionTabAdvanced = "3D-Profi (12)",
            ActionTabTriggers = "Auslöser (9)",
            BongoOnTypeLabel = "Tippt beim Schreiben mit",
            BlockedByTyping = "Aus, während das Tier mittippt", BlockedByHiddenPet = "Tier ist ausgeblendet",
            LookPatternLabel = "Muster",
            LookFurLabel = "Fell",
            LookMarkLabel = "Zeichn.",
            LookEyeLabel = "Augen",
            LookResetBtn = "Reset",
            ReactionsResetBtn = "Alle an",
            ShowcaseBtn = "Show",
            SafeClearanceLabel = "Klickpunkt freihalten",
            MarkerStyleLabel = "Markierung:",
            SettingsPageGeneral = "Allgemein",
            SettingsPageHotkeys = "Kürzel",
            SettingsPageLanguages = "Sprache",
            LangSearchPlaceholder = "Sprache suchen (Việt, 日本語, de…)",
            LangSearchNoResult = "Keine Sprache gefunden",
            LangSearchClear = "Leeren",
            LangPickerHint = "Aus 20 Sprachen wählen…",
            HotkeyZoomLabel = "Lupen-Zoom / Spotlight-Größe",
            ToggleHotkeyLabel = "Pause / Fortsetzen",
            HotkeyRecordPrompt = "Tasten drücken…",
            HotkeyConflictMsg = "Dieses Kürzel ist belegt. Wähle ein anderes mit Strg oder Alt.",
            DropPackOverlay = ".petpack zum Importieren ablegen",
            CursorSection = "Charakter-Requisiten & Spielzeug",
            CursorSafeNote = "Sofortwechsel · Beim Beenden wiederhergestellt",
            CursorImport = "Eigenen Cursor importieren (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Import (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Erweitert (Hotspot / .ani / .gif)…",
            FullCursorPackLabel = "Volles Windows-Cursorpaket (Laden / Link / Scrollen)",
            SignatureAutoTitle = "Passendes Charakter-Requisit folgen",
            SignatureAutoBadge = "Auto",
            LaserTrailLabel = "Laserspur",
            ToyReactionLabel = "Spielzeug-Reaktion",
            CursorDialogTitle = "Eigenen Cursor wählen (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Cursor-Suite & Hotspot-Editor",
            CursorEditorPickBtn = "Wählen (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Andere Rollen automatisch aus Hauptcursor erstellen",
            CursorEditorClearRole = "Rolle leeren",
            CursorEditorResetAll = "Alles zurücks.",
            CursorEditorHotspotAuto = "Auto",
            CursorEditorHotspotHint = "Im 6×-Zoomraster klicken oder ziehen, um den exakten Klickpunkt zu setzen.",
            CursorEditorApply = "Anwenden",
            CursorEditorCancel = "Abbrechen",
            CursorEditorAutoDesc = "Automatisch erzeugt (keine eigene Datei)",
            CursorEditorErrSize = "Cursordatei überschreitet das 4-MB-Limit.",
            CursorEditorErrDecode = "Ausgewählte Cursor- oder Bilddatei konnte nicht gelesen werden.",
            CursorRoleNames = new[] { "Normal", "Hintergrund", "Ausgelastet", "Link", "Text", "Scrollen" },
            CursorOnlyBtn = "Nur Cursor",
            CursorOnlyShowBtn = "Tier zeigen",
            CursorOnlyToggle = "Tier ausblenden, Spielzeug-Cursor behalten",
            CursorOnlyNote = "Tier ausgeblendet · Cursor aktiv",
            ThrowYarnBtn = "Wollknäuel werfen",
            PutYarnBtn = "Wollknäuel weg",
            ShowBonesChip = "3D-Knochen",
            MenuOpen = "Studio öffnen",
            MenuCharacters = "3D-Charaktere",
            MenuFishCursor = "Fisch-Cursor",
            MenuCursorOnly = "Tier ausblenden (nur Cursor)",
            MenuThrowYarn = "Wollknäuel werfen",
            MenuPutYarn = "Wollknäuel wegräumen",
            MenuPause = "Alles pausieren",
            MenuQuit = "MyCursorPet 3D beenden",
            MenuStateOn = "An",
            MenuStateOff = "Aus",
            MenuCustomizeBtn = "Studio öffnen",
            VolumeSection = "Lautstärke",
            SoundToggleLabel = "Soundeffekte",
            OpacitySection = "Deckkraft",
            YarnLabel = "Wollknäuel beim Ziehen",
            CaptureHideLabel = "Bei Aufnahme ausblenden",
            HideTypingLabel = "Beim Tippen verblassen",
            HideFullscreenLabel = "Im Vollbild ausblenden",
            ShrinkMenuLabel = "Bei Menüs verkleinern",
            AllowSleepLabel = "Bei Ruhe einnicken",
            AvoidTextLabel = "Text nicht verdecken",
            FindSpaceLabel = "Freien Platz suchen",
            ReactSystemLabel = "Systemreaktionen",
            StartLoginLabel = "Mit Windows starten",
            LanguageSection = "Oberflächensprache",
            Pause = "Pause",
            Resume = "Weiter",
            Quit = "Beenden",
            Mute = "Stumm",
            Timeout = "Start-Zeitüberschreitung",
            RunningNote = "Live 3D VSync · D3D11 GPU",
            PausedNote = "Pausiert",
            GroupNames = new[] { "Katzen (8)", "Chiikawa (8)", "Pets (8)", "Helden (12)", "Wildtiere (6)" },
            GroupShortNames = new[] { "Katzen", "Chiikawa", "Pets", "Helden", "Wild" },
            Coats = new[]
            {
                "Schwarze Katze", "Rotgetigert", "Weiß · Herz", "Glückskatze", "Silbertiger", "Grautiger", "Siamkatze", "Nikolaus-Katze",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Blitz)", "Emberfox (Feuer)", "Frostbun (Eis)", "Bouldor (Beben)", "Duskclaw (Schatten)", "Novahound (Sterne)",
                "Rotfuchs", "Roter Panda", "Korallenkrabbe", "Golden Retriever", "Zen-Capybara", "Kaiserpinguin",
                "Tideguin (Wasser)", "Bloompan (Natur)", "Galewolf (Wind)", "Solalion (Sonne)", "Pulsechip (Schall)", "Prismbara (Kristall)"
            },
            Cursors = new[]
            {
                "Standard", "Laserpunkt", "Trockenfisch", "Wollknäuel", "Federspiel", "Stoffmaus", "Minipunkt", "Eigenes Bild",
                "Charakter-Item", "Kriegerschwert", "Märchenbuch", "Rosa Pfirsich", "Frische Möhre", "Pfotenabdruck"
            },
            PropNames = new[]
            {
                "Trockenfisch", "Zuckerstange", "Rosa Sasumata", "Blaue Sasumata", "Usagi-Stab",
                "Rosa Pfirsich", "Kriegerschwert", "Schaumgetränk", "Ramen-Schale", "Märchenbuch",
                "Schlüssel-Möhre", "Tennisball", "Großer Knochen", "Rosa Herzkissen", "Brathähnchen",
                "Eichel", "Schneebesen", "Sonnenblumenkern",
                "Blitzbolzen", "Feuerkugel", "Eiskristall", "Bebenhammer", "Schattenmaske", "Sternenstab",
                "Waldbeere", "Bambussprosse", "Perlenmuschel", "Frisbee", "Gold-Yuzu", "Silbersardine",
                "Hydro-Dreizack", "Blütenfächer", "Zyklon-Shuriken", "Sonnenschild", "Schall-Mikro", "Prismakristall"
            },
            PowerNames = new[] { "Auto", "Aus", "Blitz", "Feuer", "Eis", "Beben", "Schatten", "Sterne", "Wasser", "Natur", "Wind", "Sonne", "Schall", "Kristall" },
            IdleToyNames = new[] { "Keine", "Zufall", "Wolle", "Maus", "Feder", "Fisch" },
            ThemeNames = new[] { "Warm-Bernstein", "Rote Wolle", "Goldkatze" },
            ShadingNames = new[] { "Weich 3D", "Flach", "Samt" },
            OutlineNames = new[] { "Auto", "Sticker", "Fein", "Aus" },
            CoatVariantNames = new[] { "Original", "Muster 1", "Muster 2" },
            CoatVariantTags = new[] { "Lynx", "Stern", "Schneeweiß", "Van-Muster", "Weiße Socken", "Stirnstern", "Winter", "Abendrot", "Mondlicht", "Gold" },
            ReactionNames = new[] { "Klick-Pfote", "Scroll-Rolle", "Schüttel-Dreh", "Zieh-Wolle", "Lautstärke-Taste", "Warte-Dreh", "Sprung & Drift", "Ruhe-Macken", "Leise Schritte" },
            Sizes = new[] { "Winzig", "Klein", "Mittel", "Groß", "Riesig" },
            StudioActions = new[]
            {
                "Gesicht putzen", "Milchtritt", "Beutesprung", "Rufen",
                "Linke Pfote", "Rechte Pfote", "Beide Pfoten", "Rolle",
                "Freuden-Dreh", "Schwindel-Fall", "Nickerchen", "Strecken",
                "Ohr kratzen", "Falter jagen", "Spielen", "Schreckhüpfer",
                "Rückwärtssalto", "Power-Drift", "Anschleichen", "Schwanz jagen",
                "Winken", "Großer Nieser", "Großes Gähnen", "Bauchrolle",
                "Siegestanz", "Rand-Spähen", "Bongo-Pfoten", "Spezialmove"
            },
            QuickChips = new[] { "Putzen", "Spielen", "3 Pfoten", "Knochen" }
        },
        // 9: Portuguese (Brazil) (pt-BR)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Clique: menu · Duplo clique: painel",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Palco 3D",
            StageDragHint = "Arraste · 2× reseta",
            HotkeyHint = "←/→ mascote · 1–6 abas · Espaço patada · B ossos",
            TabLook = "Mascotes",
            TabCursor = "Cursor",
            TabActions = "Ações",
            TabSettings = "Ajustes",
            TabTools = "Ferramentas",
            TabSupport = "Apoio",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (Internacional)",
            DonateCopyAll = "Copiar tudo",
            DonateCopied = "Copiado",
            DonateClickHint = "Clique em qualquer linha para copiar o valor exato para a área de transferência.",
            DonateQrTitle = "VietQR (Vietnã)",
            DonateQrDesc = "Escaneie com qualquer app bancário do Vietnã para transferência instantânea 24/7.",
            DonateCopyAcct = "Copiar conta",
            DonateSaveQr = "Salvar QR…",
            DonateDirectNote = "Transferência direta para NGUYEN DUC QUI (VietinBank) · Sem taxa de plataforma.",
            ToolsCapSection = "Captura de tela, Desenho vetorial, Fixar e Compartilhar",
            ToolsProdSection = "Produtividade em 1 segundo e Apresentação",
            ToolsCompSection = "Companheiro esperto e .petpack",
            ToolsHotkeyHint = "Alt + tecla",
            ToolSnip = "Capturar",
            ToolPin = "Fixar",
            ToolHistory = "Histórico",
            ToolGif = "Gravar GIF",
            ToolCaptureWithPet = "Incluir mascote na captura",
            ToolDropShelf = "Cesta de arquivos",
            ToolOcr = "OCR",
            ToolColor = "Cor",
            ToolRuler = "Régua",
            ToolClip = "Clipes",
            ToolLiveDraw = "Desenho vivo",
            ToolSpotlight = "Holofote",
            ToolMagnifier = "Lupa",
            ToolPresHud = "HUD Teclas",
            ToolStickyNote = "Nota",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Grupo de mascotes",
            ToolMusicDance = "Dança musical",
            ToolEyeRest = "Pausa 20m",
            ToolHydration = "Beber água",
            ToolContextAware = "Contexto IDE/Bat.",
            ToolExportPack = "Exportar .petpack…",
            ToolImportPack = "Importar .petpack…",
            TrayQuickSnip = "Capturar",
            TrayQuickPin = "Fixar",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Nota",
            CoatSection = "Escolher personagem 3D (42)",
            RandomCoat = "Aleatório",
            SizeSection = "Tamanho do mascote",
            PowerSection = "Superpoderes GPU",
            IdleToySection = "Brinquedo quando ocioso",
            ThemeSection = "Tema do estúdio",
            ActionTabBasic = "Clássicas (16)",
            ActionTabAdvanced = "Avançadas 3D (12)",
            ActionTabTriggers = "Gatilhos (9)",
            BongoOnTypeLabel = "Digita junto com você",
            BlockedByTyping = "Desativado enquanto digita junto", BlockedByHiddenPet = "Mascote oculto",
            LookPatternLabel = "Padrão",
            LookFurLabel = "Pelo",
            LookMarkLabel = "Marcas",
            LookEyeLabel = "Olhos",
            LookResetBtn = "Padrão",
            ReactionsResetBtn = "Ativar tudo",
            ShowcaseBtn = "Vitrine",
            SafeClearanceLabel = "Liberar ponto de clique",
            MarkerStyleLabel = "Marcador:",
            SettingsPageGeneral = "Geral",
            SettingsPageHotkeys = "Atalhos",
            SettingsPageLanguages = "Idioma",
            LangSearchPlaceholder = "Buscar idioma (Việt, 日本語, pt…)",
            LangSearchNoResult = "Nenhum idioma encontrado",
            LangSearchClear = "Limpar",
            LangPickerHint = "Buscar entre 20 idiomas…",
            HotkeyZoomLabel = "Zoom da lupa / tamanho do holofote",
            ToggleHotkeyLabel = "Pausar / retomar",
            HotkeyRecordPrompt = "Pressione… (Esc)",
            HotkeyConflictMsg = "Este atalho já está em uso. Escolha outro com Ctrl ou Alt.",
            DropPackOverlay = "Solte o arquivo .petpack para importar",
            CursorSection = "Itens exclusivos e brinquedos",
            CursorSafeNote = "Troca imediata · Restaura ao sair",
            CursorImport = "Importar cursor personalizado (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Importar (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Avançado (Hotspot / .ani / .gif)…",
            FullCursorPackLabel = "Pacote completo Windows (Carregando / Link / Rolar)",
            SignatureAutoTitle = "Seguir item exclusivo do mascote",
            SignatureAutoBadge = "Auto",
            LaserTrailLabel = "Rastro laser",
            ToyReactionLabel = "Reação ao brinquedo",
            CursorDialogTitle = "Escolher cursor personalizado (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Editor de cursores e ponto de clique (Hotspot)",
            CursorEditorPickBtn = "Escolher (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Gerar outros papéis a partir do principal",
            CursorEditorClearRole = "Limpar papel",
            CursorEditorResetAll = "Resetar tudo",
            CursorEditorHotspotAuto = "Auto",
            CursorEditorHotspotHint = "Clique ou arraste na grade ampliada 6× para definir o pixel exato do clique.",
            CursorEditorApply = "Aplicar",
            CursorEditorCancel = "Cancelar",
            CursorEditorAutoDesc = "Gerado automaticamente (sem arquivo próprio)",
            CursorEditorErrSize = "O arquivo de cursor excede o limite de 4 MB.",
            CursorEditorErrDecode = "Não foi possível decodificar o arquivo de cursor ou imagem.",
            CursorRoleNames = new[] { "Normal", "Em fundo", "Ocupado", "Link", "Texto", "Rolagem" },
            CursorOnlyBtn = "Só cursor",
            CursorOnlyShowBtn = "Mostrar mascote",
            CursorOnlyToggle = "Ocultar mascote e manter o cursor ativo",
            CursorOnlyNote = "Mascote oculto · cursor ativo",
            ThrowYarnBtn = "Jogar novelo",
            PutYarnBtn = "Guardar novelo",
            ShowBonesChip = "Ossos 3D",
            MenuOpen = "Abrir estúdio",
            MenuCharacters = "Personagens 3D",
            MenuFishCursor = "Cursor peixe",
            MenuCursorOnly = "Ocultar mascote (só cursor)",
            MenuThrowYarn = "Jogar novelo de lã",
            MenuPutYarn = "Guardar novelo de lã",
            MenuPause = "Pausar tudo",
            MenuQuit = "Sair do MyCursorPet 3D",
            MenuStateOn = "Ligado",
            MenuStateOff = "Desligado",
            MenuCustomizeBtn = "Abrir estúdio",
            VolumeSection = "Volume dos efeitos",
            SoundToggleLabel = "Efeitos sonoros",
            OpacitySection = "Opacidade do mascote",
            YarnLabel = "Novelo ao arrastar",
            CaptureHideLabel = "Ocultar em capturas",
            HideTypingLabel = "Esmaecer ao digitar",
            HideFullscreenLabel = "Ocultar em tela cheia",
            ShrinkMenuLabel = "Encolher perto de menus",
            AllowSleepLabel = "Cochilar quando ocioso",
            AvoidTextLabel = "Não cobrir texto",
            FindSpaceLabel = "Ficar em espaço livre",
            ReactSystemLabel = "Reações do sistema",
            StartLoginLabel = "Iniciar com o Windows",
            LanguageSection = "Idioma da interface",
            Pause = "Pausar",
            Resume = "Retomar",
            Quit = "Sair",
            Mute = "Mudo",
            Timeout = "Tempo limite ao iniciar",
            RunningNote = "3D ao vivo VSync · GPU D3D11",
            PausedNote = "Pausado",
            GroupNames = new[] { "Gatos (8)", "Chiikawa (8)", "Pets (8)", "Heróis (12)", "Selvagens (6)" },
            GroupShortNames = new[] { "Gatos", "Chiikawa", "Pets", "Heróis", "Selvagens" },
            Coats = new[]
            {
                "Gato Preto", "Laranja Tigrado", "Branco · Coração", "Tricolor", "Prata Tigrado", "Rajado Cinza", "Siamês", "Gato Noel",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Raio)", "Emberfox (Fogo)", "Frostbun (Gelo)", "Bouldor (Tremor)", "Duskclaw (Sombra)", "Novahound (Estrelas)",
                "Raposa Vermelha", "Panda Vermelho", "Caranguejo Coral", "Golden Retriever", "Capivara Zen", "Pinguim Imperador",
                "Tideguin (Água)", "Bloompan (Flora)", "Galewolf (Vento)", "Solalion (Sol)", "Pulsechip (Som)", "Prismbara (Cristal)"
            },
            Cursors = new[]
            {
                "Padrão", "Ponto laser", "Peixe seco", "Novelo de lã", "Pena brinquedo", "Ratinho pano", "Miniponto", "Imagem própria",
                "Item exclusivo", "Espada guerreira", "Livro antigo", "Pêssego rosa", "Cenoura fresca", "Patinha"
            },
            PropNames = new[]
            {
                "Peixe seco", "Bengala doce", "Sasumata rosa", "Sasumata azul", "Cajado Usagi",
                "Pêssego rosa", "Espada guerreira", "Bebida cremosa", "Tigela de lámen", "Livro antigo",
                "Cenoura-chave", "Bola de tênis", "Ossão", "Almofada coração", "Frango assado",
                "Bolota", "Batedor", "Semente girassol",
                "Raio elétrico", "Orbe de fogo", "Cristal de gelo", "Martelo sísmico", "Máscara sombria", "Varinha estelar",
                "Fruta silvestre", "Broto de bambu", "Concha pérola", "Disco voador", "Yuzu dourado", "Sardinha prata",
                "Tridente marinho", "Leque floral", "Shuriken ciclone", "Escudo solar", "Microfone sônico", "Cristal prisma"
            },
            PowerNames = new[] { "Auto", "Não", "Raio", "Fogo", "Gelo", "Tremor", "Sombra", "Estrelas", "Água", "Flora", "Vento", "Sol", "Som", "Cristal" },
            IdleToyNames = new[] { "Nenhum", "Surpresa", "Novelo", "Ratinho", "Pena", "Peixe" },
            ThemeNames = new[] { "Âmbar quente", "Lã vermelha", "Gato dourado" },
            ShadingNames = new[] { "3D Suave", "Plano", "Veludo" },
            OutlineNames = new[] { "Auto", "Adesivo", "Fino", "Sem" },
            CoatVariantNames = new[] { "Original", "Padrão 1", "Padrão 2" },
            CoatVariantTags = new[] { "Lynx", "Estrela", "Neve pura", "Van turco", "Meias br.", "Estrela", "Inverno", "Pôr do sol", "Luar", "Dourado" },
            ReactionNames = new[] { "Patada clique", "Rolar scroll", "Tontura agitar", "Novelo arraste", "Teclas volume", "Giro ocupado", "Salto e drift", "Manias ociosas", "Passos suaves" },
            Sizes = new[] { "Minúsculo", "Pequeno", "Médio", "Grande", "Gigante" },
            StudioActions = new[]
            {
                "Lavar rosto", "Amassar pãozinho", "Salto caçador", "Chamado",
                "Patada esq.", "Patada dir.", "Patada dupla", "Cambalhota",
                "Giro alegre", "Tombo tonto", "Cochilo", "Espreguiçar",
                "Coçar orelha", "Caçar borboleta", "Brincar", "Pulo susto",
                "Mortal atrás", "Drift turbo", "Espreita furtiva", "Perseguir rabo",
                "Acenar de pé", "Espirro forte", "Bocejo e sacudir", "Barriga cima",
                "Dança vitória", "Espiar borda", "Patinhas bongo", "Golpe especial"
            },
            QuickChips = new[] { "Lavar", "Brincar", "3 patadas", "Ossos" }
        },
        // 10: Russian (ru)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Клик: меню · Двойной: настройки",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "3D-сцена",
            StageDragHint = "Тянуть · 2× сброс",
            HotkeyHint = "←/→ питомец · 1–6 вкладки · Пробел лапа · B кости",
            TabLook = "Питомцы",
            TabCursor = "Курсор",
            TabActions = "Действия",
            TabSettings = "Настройки",
            TabTools = "Утилиты",
            TabSupport = "Поддержка",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (Международ.)",
            DonateCopyAll = "Копир. всё",
            DonateCopied = "Скопировано",
            DonateClickHint = "Нажмите любую строку, чтобы точно скопировать её в буфер обмена.",
            DonateQrTitle = "VietQR (Вьетнам)",
            DonateQrDesc = "Сканируйте в любом банке Вьетнама для мгновенного перевода 24/7.",
            DonateCopyAcct = "Коп. счёт",
            DonateSaveQr = "Сохранить QR…",
            DonateDirectNote = "Прямой перевод на счёт NGUYEN DUC QUI (VietinBank) · Без комиссии платформ.",
            ToolsCapSection = "Скриншоты, Вектор-рисунок, Закрепление и Обмен",
            ToolsProdSection = "Быстрые инструменты и Презентация",
            ToolsCompSection = "Умный спутник и .petpack",
            ToolsHotkeyHint = "Alt + клавиша",
            ToolSnip = "Снимок",
            ToolPin = "Закреп",
            ToolHistory = "История",
            ToolGif = "Запись GIF",
            ToolCaptureWithPet = "Снимать вместе с питомцем",
            ToolDropShelf = "Корзина файлов",
            ToolOcr = "OCR",
            ToolColor = "Пипетка",
            ToolRuler = "Линейка",
            ToolClip = "Буфер",
            ToolLiveDraw = "Рисунок",
            ToolSpotlight = "Прожектор",
            ToolMagnifier = "Лупа",
            ToolPresHud = "HUD Клавиш",
            ToolStickyNote = "Заметка",
            ToolPomodoro = "Помодоро",
            SquadSettingLabel = "Отряд питомцев",
            ToolMusicDance = "Танец под музыку",
            ToolEyeRest = "Отдых глаз 20м",
            ToolHydration = "Выпить воды",
            ToolContextAware = "Контекст IDE/Бат.",
            ToolExportPack = "Экспорт .petpack…",
            ToolImportPack = "Импорт .petpack…",
            TrayQuickSnip = "Снимок",
            TrayQuickPin = "Закреп",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Заметка",
            CoatSection = "Выбор 3D-персонажа (42)",
            RandomCoat = "Случайный",
            SizeSection = "Размер питомца",
            PowerSection = "GPU-суперсилы",
            IdleToySection = "Игрушка при простое",
            ThemeSection = "Тема оформления",
            ActionTabBasic = "Базовые (16)",
            ActionTabAdvanced = "3D-трюки (12)",
            ActionTabTriggers = "Реакции (9)",
            BongoOnTypeLabel = "Печатает вместе с вами",
            BlockedByTyping = "Отключено при печати с питомцем", BlockedByHiddenPet = "Питомец скрыт",
            LookPatternLabel = "Узор",
            LookFurLabel = "Шерсть",
            LookMarkLabel = "Отметки",
            LookEyeLabel = "Глаза",
            LookResetBtn = "Сброс",
            ReactionsResetBtn = "Включить все",
            ShowcaseBtn = "Показ",
            SafeClearanceLabel = "Не закрывать точку клика",
            MarkerStyleLabel = "Маркер:",
            SettingsPageGeneral = "Общие",
            SettingsPageHotkeys = "Клавиши",
            SettingsPageLanguages = "Язык",
            LangSearchPlaceholder = "Поиск языка (Việt, 日本語, ru…)",
            LangSearchNoResult = "Языки не найдены",
            LangSearchClear = "Сбросить",
            LangPickerHint = "Выбрать из 20 языков…",
            HotkeyZoomLabel = "Зум лупы / размер прожектора",
            ToggleHotkeyLabel = "Пауза / продолжить",
            HotkeyRecordPrompt = "Нажмите… (Esc)",
            HotkeyConflictMsg = "Это сочетание уже занято. Выберите другое с Ctrl или Alt.",
            DropPackOverlay = "Перетащите .petpack для импорта",
            CursorSection = "Фирменные предметы и игрушки",
            CursorSafeNote = "Мгновенная смена · Возврат при выходе",
            CursorImport = "Импорт своего курсора (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Импорт (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Настройка (Точка / .ani / .gif)…",
            FullCursorPackLabel = "Полный набор Windows (Загрузка / Ссылка / Прокрутка)",
            SignatureAutoTitle = "Автовыбор предмета питомца",
            SignatureAutoBadge = "Авто",
            LaserTrailLabel = "След лазера",
            ToyReactionLabel = "Реакция на игрушку",
            CursorDialogTitle = "Выберите файл курсора (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Редактор курсоров и точки клика (Hotspot)",
            CursorEditorPickBtn = "Файл (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Создать остальные роли из основного",
            CursorEditorClearRole = "Очистить роль",
            CursorEditorResetAll = "Сбросить всё",
            CursorEditorHotspotAuto = "Авто",
            CursorEditorHotspotHint = "Кликните или потяните по сетке 6×, чтобы задать точный пиксель клика.",
            CursorEditorApply = "Применить",
            CursorEditorCancel = "Отмена",
            CursorEditorAutoDesc = "Создано автоматически (файл не задан)",
            CursorEditorErrSize = "Размер файла курсора превышает 4 МБ.",
            CursorEditorErrDecode = "Не удалось прочитать файл курсора или изображения.",
            CursorRoleNames = new[] { "Обычный", "Фон", "Занят", "Ссылка", "Текст", "Прокрутка" },
            CursorOnlyBtn = "Только курсор",
            CursorOnlyShowBtn = "Показать питомца",
            CursorOnlyToggle = "Скрыть питомца, оставить курсор",
            CursorOnlyNote = "Питомец скрыт · курсор активен",
            ThrowYarnBtn = "Бросить клубок",
            PutYarnBtn = "Убрать клубок",
            ShowBonesChip = "3D-кости",
            MenuOpen = "Открыть студию",
            MenuCharacters = "3D-персонажи",
            MenuFishCursor = "Курсор-рыбка",
            MenuCursorOnly = "Скрыть питомца (только курсор)",
            MenuThrowYarn = "Бросить клубок ниток",
            MenuPutYarn = "Убрать клубок ниток",
            MenuPause = "Пауза для всего",
            MenuQuit = "Выход из MyCursorPet 3D",
            MenuStateOn = "Вкл",
            MenuStateOff = "Выкл",
            MenuCustomizeBtn = "Открыть студию",
            VolumeSection = "Громкость эффектов",
            SoundToggleLabel = "Звуковые эффекты",
            OpacitySection = "Непрозрачность",
            YarnLabel = "Клубок при перетаскивании",
            CaptureHideLabel = "Скрывать на снимках",
            HideTypingLabel = "Бледнеть при печати",
            HideFullscreenLabel = "Скрывать в полном экране",
            ShrinkMenuLabel = "Уменьшать у меню",
            AllowSleepLabel = "Дремать при простое",
            AvoidTextLabel = "Не закрывать текст",
            FindSpaceLabel = "Вставать на пустое место",
            ReactSystemLabel = "Реакция на систему",
            StartLoginLabel = "Запускать с Windows",
            LanguageSection = "Язык интерфейса",
            Pause = "Пауза",
            Resume = "Продолжить",
            Quit = "Выход",
            Mute = "Без звука",
            Timeout = "Превышено время запуска",
            RunningNote = "3D VSync · GPU D3D11",
            PausedNote = "На паузе",
            GroupNames = new[] { "Коты (8)", "Chiikawa (8)", "Тайная жизнь (8)", "Герои (12)", "Дикие (6)" },
            GroupShortNames = new[] { "Коты", "Chiikawa", "Звери", "Герои", "Дикие" },
            Coats = new[]
            {
                "Чёрный кот", "Рыжий полосатый", "Белый · Сердце", "Трёхцветный", "Серебристый", "Серый полосатый", "Сиамский", "Новогодний кот",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Молния)", "Emberfox (Огонь)", "Frostbun (Лёд)", "Bouldor (Дрожь)", "Duskclaw (Тень)", "Novahound (Звёзды)",
                "Рыжая лиса", "Красная панда", "Коралловый краб", "Золотистый ретривер", "Дзен-капибара", "Императорский пингвин",
                "Tideguin (Вода)", "Bloompan (Цветы)", "Galewolf (Ветер)", "Solalion (Солнце)", "Pulsechip (Звук)", "Prismbara (Кристалл)"
            },
            Cursors = new[]
            {
                "Системный", "Лазерная точка", "Сушёная рыбка", "Клубок ниток", "Пёрышко", "Игрушка-мышь", "Мини-точка", "Своя картинка",
                "Предмет героя", "Меч воина", "Старая книга", "Розовый персик", "Морковка", "След лапки"
            },
            PropNames = new[]
            {
                "Сушёная рыбка", "Карамельная трость", "Розовая сасумата", "Синяя сасумата", "Посох Усаги",
                "Розовый персик", "Меч воина", "Пенный напиток", "Миска рамена", "Старая книга",
                "Морковь-ключ", "Теннисный мяч", "Большая кость", "Подушка-сердце", "Жареная курочка",
                "Жёлудь", "Венчик", "Семечка",
                "Разряд молнии", "Огненный шар", "Ледяной кристалл", "Молот дрожи", "Маска тени", "Звёздный жезл",
                "Лесная ягода", "Побег бамбука", "Жемчужная раковина", "Фрисби", "Золотой юдзу", "Серебряная рыбка",
                "Трезубец волн", "Веер сакуры", "Сюрикен ветра", "Солнечный щит", "Звуковой микрофон", "Кристалл-призма"
            },
            PowerNames = new[] { "Авто", "Выкл", "Молния", "Огонь", "Лёд", "Дрожь", "Тень", "Звёзды", "Вода", "Цветы", "Ветер", "Солнце", "Звук", "Кристалл" },
            IdleToyNames = new[] { "Нет", "Сюрприз", "Клубок", "Мышка", "Перо", "Рыбка" },
            ThemeNames = new[] { "Тёплый янтарь", "Красная пряжа", "Золотой кот" },
            ShadingNames = new[] { "Мягкое 3D", "Плоское", "Бархат" },
            OutlineNames = new[] { "Авто", "Стикер", "Тонкий", "Нет" },
            CoatVariantNames = new[] { "Оригинал", "Узор 1", "Узор 2" },
            CoatVariantTags = new[] { "Линкс", "Звезда", "Белоснеж.", "Ван", "Носочки", "Звёздочка", "Зима", "Закат", "Лунный", "Золотой" },
            ReactionNames = new[] { "Хлопок кликом", "Кувырок колесом", "Тряска-кружение", "Клубок при тяге", "Клавиши звука", "Вращение занят", "Прыжок и дрифт", "Проделки простоя", "Тихие шаги" },
            Sizes = new[] { "Кроха", "Малый", "Средний", "Большой", "Огромный" },
            StudioActions = new[]
            {
                "Умывание", "Мять лапками", "Прыжок охотника", "Голос",
                "Левая лапа", "Правая лапа", "Обе лапы", "Кувырок",
                "Весёлый волчок", "Головокружение", "Дрёма", "Потягушки",
                "Почесать ухо", "Ловля бабочки", "Игра с игрушкой", "Испуг-прыжок",
                "Сальто назад", "Турбо-дрифт", "Красться к цели", "Погоня за хвостом",
                "Помахать лапой", "Громкий чих", "Большой зевок", "Пузом кверху",
                "Танец победы", "Выглянуть с края", "Лапки бонго", "Коронный приём"
            },
            QuickChips = new[] { "Умыться", "Игрушка", "3 хлопка", "Кости" }
        },
        // 11: Indonesian (id)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Klik: menu · Klik ganda: studio",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Panggung 3D",
            StageDragHint = "Seret · 2× reset",
            HotkeyHint = "←/→ karakter · 1–6 tab · Spasi tepuk · B tulang",
            TabLook = "Karakter",
            TabCursor = "Kursor",
            TabActions = "Aksi",
            TabSettings = "Setelan",
            TabTools = "Alat",
            TabSupport = "Dukung",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (Internasional)",
            DonateCopyAll = "Salin semua",
            DonateCopied = "Tersalin",
            DonateClickHint = "Klik baris mana pun untuk menyalin nilai persis ke papan klip.",
            DonateQrTitle = "VietQR (Vietnam)",
            DonateQrDesc = "Pindai dengan aplikasi bank Vietnam mana pun untuk transfer instan 24/7.",
            DonateCopyAcct = "Salin Rek.",
            DonateSaveQr = "Simpan QR…",
            DonateDirectNote = "Transfer langsung ke NGUYEN DUC QUI (VietinBank) · Tanpa potongan platform.",
            ToolsCapSection = "Tangkapan Layar, Gambar Vektor, Sematkan & Bagikan",
            ToolsProdSection = "Produktivitas 1 Detik & Presentasi",
            ToolsCompSection = "Pendamping Pintar & .petpack",
            ToolsHotkeyHint = "Alt + tombol",
            ToolSnip = "Tangkap",
            ToolPin = "Sematkan",
            ToolHistory = "Riwayat",
            ToolGif = "Rekam GIF",
            ToolCaptureWithPet = "Sertakan hewan saat tangkap",
            ToolDropShelf = "Keranjang File",
            ToolOcr = "OCR",
            ToolColor = "Warna",
            ToolRuler = "Penggaris",
            ToolClip = "Klip",
            ToolLiveDraw = "Gambar Layar",
            ToolSpotlight = "Sorotan",
            ToolMagnifier = "Kaca Pembesar",
            ToolPresHud = "HUD Tombol",
            ToolStickyNote = "Catatan",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Regu hewan pendamping",
            ToolMusicDance = "Goyang musik",
            ToolEyeRest = "Rehat mata 20m",
            ToolHydration = "Ingat minum",
            ToolContextAware = "Konteks IDE/Bat.",
            ToolExportPack = "Ekspor .petpack…",
            ToolImportPack = "Impor .petpack…",
            TrayQuickSnip = "Tangkap",
            TrayQuickPin = "Sematkan",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Catatan",
            CoatSection = "Pilih Karakter 3D (42)",
            RandomCoat = "Acak",
            SizeSection = "Ukuran Hewan",
            PowerSection = "Kekuatan Super GPU",
            IdleToySection = "Mainan Saat Menganggur",
            ThemeSection = "Tema Tampilan Studio",
            ActionTabBasic = "Dasar (16)",
            ActionTabAdvanced = "Lanjutan 3D (12)",
            ActionTabTriggers = "Pemicu (9)",
            BongoOnTypeLabel = "Ikut mengetik bersamamu",
            BlockedByTyping = "Nonaktif saat ikut mengetik", BlockedByHiddenPet = "Hewan disembunyikan",
            LookPatternLabel = "Corak",
            LookFurLabel = "Bulu",
            LookMarkLabel = "Motif",
            LookEyeLabel = "Mata",
            LookResetBtn = "Asli",
            ReactionsResetBtn = "Aktifkan Semua",
            ShowcaseBtn = "Peragakan",
            SafeClearanceLabel = "Jauhi titik klik",
            MarkerStyleLabel = "Penanda:",
            SettingsPageGeneral = "Umum",
            SettingsPageHotkeys = "Pintasan",
            SettingsPageLanguages = "Bahasa",
            LangSearchPlaceholder = "Cari bahasa (Việt, 日本語, id…)",
            LangSearchNoResult = "Bahasa tidak ditemukan",
            LangSearchClear = "Hapus",
            LangPickerHint = "Cari dari 20 bahasa…",
            HotkeyZoomLabel = "Zoom pembesar / ukuran sorotan",
            ToggleHotkeyLabel = "Jeda / lanjutkan",
            HotkeyRecordPrompt = "Tekan tombol… (Esc)",
            HotkeyConflictMsg = "Pintasan ini sudah dipakai. Pilih kombinasi lain dengan Ctrl atau Alt.",
            DropPackOverlay = "Lepas file .petpack untuk mengimpor",
            CursorSection = "Benda Khas & Mainan Kursor",
            CursorSafeNote = "Ganti seketika · Pulih otomatis saat keluar",
            CursorImport = "Impor Kursor Kustom (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Impor (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Lanjutan (Hotspot / .ani / .gif)…",
            FullCursorPackLabel = "Paket Kursor Windows Lengkap (Memuat / Tautan / Gulir)",
            SignatureAutoTitle = "Ikuti benda khas karakter (otomatis)",
            SignatureAutoBadge = "Otomatis",
            LaserTrailLabel = "Jejak laser",
            ToyReactionLabel = "Reaksi mainan",
            CursorDialogTitle = "Pilih File Kursor Kustom (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Editor Paket Kursor & Titik Klik (Hotspot)",
            CursorEditorPickBtn = "Pilih (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Buat peran lain otomatis dari Kursor Utama",
            CursorEditorClearRole = "Hapus Peran",
            CursorEditorResetAll = "Atur Ulang",
            CursorEditorHotspotAuto = "Otomatis",
            CursorEditorHotspotHint = "Klik atau seret di kisi perbesaran 6× untuk mengatur piksel titik klik secara tepat.",
            CursorEditorApply = "Terapkan",
            CursorEditorCancel = "Batal",
            CursorEditorAutoDesc = "Dibuat otomatis (belum ada file khusus)",
            CursorEditorErrSize = "File kursor melebihi batas 4 MB.",
            CursorEditorErrDecode = "Tidak dapat membaca file kursor atau gambar yang dipilih.",
            CursorRoleNames = new[] { "Normal", "Latar", "Sibuk", "Tautan", "Teks", "Gulir" },
            CursorOnlyBtn = "Kursor Saja",
            CursorOnlyShowBtn = "Tampilkan Hewan",
            CursorOnlyToggle = "Sembunyikan hewan, tetap pakai kursor mainan",
            CursorOnlyNote = "Hewan disembunyikan · kursor aktif",
            ThrowYarnBtn = "Lempar Bola Benang",
            PutYarnBtn = "Simpan Bola Benang",
            ShowBonesChip = "Tulang 3D",
            MenuOpen = "Buka Studio",
            MenuCharacters = "Karakter 3D",
            MenuFishCursor = "Kursor Ikan",
            MenuCursorOnly = "Sembunyikan Hewan (Kursor Saja)",
            MenuThrowYarn = "Lempar Bola Benang",
            MenuPutYarn = "Simpan Bola Benang",
            MenuPause = "Jeda Semua",
            MenuQuit = "Keluar MyCursorPet 3D",
            MenuStateOn = "Aktif",
            MenuStateOff = "Mati",
            MenuCustomizeBtn = "Buka Studio",
            VolumeSection = "Volume Efek Suara",
            SoundToggleLabel = "Efek Suara",
            OpacitySection = "Opasitas Hewan",
            YarnLabel = "Benang saat diseret",
            CaptureHideLabel = "Sembunyikan saat rekam",
            HideTypingLabel = "Memudar saat mengetik",
            HideFullscreenLabel = "Sembunyikan layar penuh",
            ShrinkMenuLabel = "Mengecil dekat menu",
            AllowSleepLabel = "Tidur siang saat diam",
            AvoidTextLabel = "Hindari menutupi teks",
            FindSpaceLabel = "Berdiri di ruang kosong",
            ReactSystemLabel = "Reaksi sistem",
            StartLoginLabel = "Mulai bersama Windows",
            LanguageSection = "Bahasa Antarmuka",
            Pause = "Jeda",
            Resume = "Lanjutkan",
            Quit = "Keluar",
            Mute = "Senyap",
            Timeout = "Waktu mulai habis",
            RunningNote = "3D VSync Langsung · GPU D3D11",
            PausedNote = "Dijeda",
            GroupNames = new[] { "Kucing (8)", "Chiikawa (8)", "Hewan Peliharaan (8)", "Pahlawan (12)", "Satwa Liar (6)" },
            GroupShortNames = new[] { "Kucing", "Chiikawa", "Peliharaan", "Pahlawan", "Satwa" },
            Coats = new[]
            {
                "Kucing Hitam", "Kucing Oren", "Putih · Hati", "Belang Tiga", "Belang Perak", "Belang Abu", "Kucing Siam", "Kucing Natal",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Petir)", "Emberfox (Api)", "Frostbun (Es)", "Bouldor (Gempa)", "Duskclaw (Bayangan)", "Novahound (Bintang)",
                "Rubah Merah", "Panda Merah", "Kepiting Karang", "Golden Retriever", "Kapibara Zen", "Penguin Kaisar",
                "Tideguin (Air)", "Bloompan (Flora)", "Galewolf (Angin)", "Solalion (Surya)", "Pulsechip (Suara)", "Prismbara (Kristal)"
            },
            Cursors = new[]
            {
                "Bawaan Sistem", "Titik Laser", "Ikan Kering", "Bola Benang", "Bulu Mainan", "Tikus Kain", "Titik Mini", "Gambar Kustom",
                "Khas Karakter", "Pedang Kesatria", "Buku Cerita", "Persik Merah Muda", "Wortel Segar", "Jejak Kaki"
            },
            PropNames = new[]
            {
                "Ikan Kering", "Permen Tongkat", "Sasumata Pink", "Sasumata Biru", "Tongkat Usagi",
                "Persik Pink", "Pedang Kesatria", "Minuman Busa", "Semangkuk Ramen", "Buku Cerita",
                "Wortel Kunci", "Bola Tenis", "Tulang Besar", "Bantal Hati", "Ayam Panggang",
                "Biji Ek", "Pengocok", "Biji Matahari",
                "Sambar Petir", "Bola Api", "Kristal Es", "Palu Gempa", "Topeng Bayangan", "Tongkat Bintang",
                "Beri Hutan", "Rebung Bambu", "Kerang Mutiara", "Cakram Terbang", "Yuzu Emas", "Sarden Perak",
                "Trisula Air", "Kipas Sakura", "Shuriken Angin", "Perisai Surya", "Mikrofon Sonik", "Kristal Prisma"
            },
            PowerNames = new[] { "Otomatis", "Mati", "Petir", "Api", "Es", "Gempa", "Bayangan", "Bintang", "Air", "Flora", "Angin", "Surya", "Suara", "Kristal" },
            IdleToyNames = new[] { "Tidak ada", "Kejutan", "Benang", "Tikus", "Bulu", "Ikan" },
            ThemeNames = new[] { "Amber Hangat", "Benang Merah", "Kucing Emas" },
            ShadingNames = new[] { "3D Lembut", "Datar", "Beludru" },
            OutlineNames = new[] { "Otomatis", "Stiker", "Tipis", "Mati" },
            CoatVariantNames = new[] { "Asli", "Varian 1", "Varian 2" },
            CoatVariantTags = new[] { "Lynx", "Bintang", "Salju", "Van Turki", "Kaus kaki", "Bintang", "Musim dingin", "Senja", "Bulan", "Emas" },
            ReactionNames = new[] { "Tepuk Klik", "Gulir Guling", "Goyang Pusing", "Seret Benang", "Tombol Volume", "Putar Sibuk", "Terjang & Drift", "Gaya Santai", "Langkah Lembut" },
            Sizes = new[] { "Mungil", "Kecil", "Sedang", "Besar", "Jumbo" },
            StudioActions = new[]
            {
                "Cuci Muka", "Memijat", "Lompat Terjang", "Bersuara",
                "Tepuk Kiri", "Tepuk Kanan", "Tepuk Dua Kaki", "Berguling",
                "Putar Bahagia", "Jatuh Pusing", "Tidur Siang", "Menggeliat",
                "Garuk Telinga", "Kejar Kupu-kupu", "Main Mainan", "Lompat Kaget",
                "Salto Belakang", "Drift Cepat", "Mengendap", "Kejar Ekor",
                "Lambaikan Tangan", "Bersin Keras", "Menguap Lebar", "Guling Perut",
                "Tari Menang", "Mengintip", "Tepuk Bongo", "Jurus Khas"
            },
            QuickChips = new[] { "Cuci Muka", "Mainan", "3 Tepukan", "Tulang" }
        },
        // 12: Thai (th)
        new Locale
        {
            FontFamily = "Leelawadee UI",
            TrayText = "MyCursorPet 3D · คลิก: เมนู · ดับเบิลคลิก: ตั้งค่า",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "เวที 3D สด",
            StageDragHint = "ลากหมุน · ดับเบิลคลิกรีเซ็ต",
            HotkeyHint = "←/→ เปลี่ยนตัว · 1–6 แท็บ · Space ตบอุ้งเท้า · B โครงกระดูก",
            TabLook = "สัตว์เลี้ยง",
            TabCursor = "เคอร์เซอร์",
            TabActions = "ท่าทาง",
            TabSettings = "ตั้งค่า",
            TabTools = "เครื่องมือ",
            TabSupport = "สนับสนุน",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (ระหว่างประเทศ)",
            DonateCopyAll = "คัดลอกทั้งหมด",
            DonateCopied = "คัดลอกแล้ว",
            DonateClickHint = "คลิกที่แถวใดก็ได้เพื่อคัดลอกข้อมูลที่ถูกต้องไปยังคลิปบอร์ด",
            DonateQrTitle = "VietQR (เวียดนาม)",
            DonateQrDesc = "สแกนด้วยแอปธนาคารเวียดนามเพื่อโอนเงินทันทีตลอด 24 ชม.",
            DonateCopyAcct = "คัดลอกเลขบัญชี",
            DonateSaveQr = "บันทึก QR…",
            DonateDirectNote = "โอนตรงถึง NGUYEN DUC QUI (VietinBank) · ไม่มีค่าธรรมเนียมแพลตฟอร์ม",
            ToolsCapSection = "จับภาพหน้าจอ วาดเวกเตอร์ ปักหมุด และแชร์",
            ToolsProdSection = "เครื่องมือทำงานไวใน 1 วินาที และนำเสนอ",
            ToolsCompSection = "เพื่อนคู่ใจอัจฉริยะ และ .petpack",
            ToolsHotkeyHint = "Alt + ปุ่ม",
            ToolSnip = "จับภาพ",
            ToolPin = "ปักหมุด",
            ToolHistory = "ประวัติภาพ",
            ToolGif = "อัด GIF",
            ToolCaptureWithPet = "รวมสัตว์เลี้ยงในภาพจับ",
            ToolDropShelf = "ตะกร้าพักไฟล์",
            ToolOcr = "OCR",
            ToolColor = "ดูดสี",
            ToolRuler = "ไม้บรรทัด",
            ToolClip = "คลิปบอร์ด",
            ToolLiveDraw = "วาดบนจอ",
            ToolSpotlight = "ไฟสปอตไลต์",
            ToolMagnifier = "แว่นขยาย",
            ToolPresHud = "HUD ปุ่มกด",
            ToolStickyNote = "โน้ตย่อ",
            ToolPomodoro = "จับเวลา",
            SquadSettingLabel = "ทีมสัตว์เลี้ยงคู่ใจ",
            ToolMusicDance = "เต้นตามเพลง",
            ToolEyeRest = "พักสายตา 20น.",
            ToolHydration = "เตือนดื่มน้ำ",
            ToolContextAware = "บริบท IDE/แบต",
            ToolExportPack = "ส่งออก .petpack…",
            ToolImportPack = "นำเข้า .petpack…",
            TrayQuickSnip = "จับภาพ",
            TrayQuickPin = "ปักหมุด",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "โน้ต",
            CoatSection = "เลือกตัวละคร 3D (42 ตัว)",
            RandomCoat = "สุ่ม",
            SizeSection = "ขนาดสัตว์เลี้ยง",
            PowerSection = "พลังซูเปอร์ฮีโร่ GPU",
            IdleToySection = "ของเล่นเมื่อว่าง",
            ThemeSection = "ธีมหน้าต่างสตูดิโอ",
            ActionTabBasic = "พื้นฐาน (16)",
            ActionTabAdvanced = "ขั้นสูง 3D (12)",
            ActionTabTriggers = "ปฏิกิริยา (9)",
            BongoOnTypeLabel = "พิมพ์คีย์บอร์ดตามคุณ",
            BlockedByTyping = "ปิดอยู่ระหว่างโหมดพิมพ์ตาม", BlockedByHiddenPet = "ซ่อนสัตว์เลี้ยงอยู่",
            LookPatternLabel = "ลวดลาย",
            LookFurLabel = "สีขน",
            LookMarkLabel = "สีลาย",
            LookEyeLabel = "สีตา",
            LookResetBtn = "คืนค่า",
            ReactionsResetBtn = "เปิดทั้งหมด",
            ShowcaseBtn = "โชว์ท่า",
            SafeClearanceLabel = "หลบจุดคลิก",
            MarkerStyleLabel = "ตัวชี้จุด:",
            SettingsPageGeneral = "ทั่วไป",
            SettingsPageHotkeys = "ปุ่มลัด",
            SettingsPageLanguages = "ภาษา",
            LangSearchPlaceholder = "ค้นหาภาษา (Việt, 日本語, th…)",
            LangSearchNoResult = "ไม่พบภาษาที่ค้นหา",
            LangSearchClear = "ล้าง",
            LangPickerHint = "เลือกจาก 20 ภาษา…",
            HotkeyZoomLabel = "กำลังขยายแว่น / ขนาดสปอตไลต์",
            ToggleHotkeyLabel = "หยุดชั่วคราว / เล่นต่อ",
            HotkeyRecordPrompt = "กดปุ่มลัด… (Esc)",
            HotkeyConflictMsg = "ปุ่มลัดนี้ถูกใช้งานแล้ว โปรดเลือกปุ่มอื่นร่วมกับ Ctrl หรือ Alt",
            DropPackOverlay = "วางไฟล์ .petpack เพื่อนำเข้า",
            CursorSection = "ไอเท็มประจำตัวและของเล่นเคอร์เซอร์",
            CursorSafeNote = "เปลี่ยนทันที · คืนค่าอัตโนมัติเมื่อออก",
            CursorImport = "นำเข้าเคอร์เซอร์เอง (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "นำเข้า (.ani/.gif/.png)…",
            CursorAdvancedBtn = "ขั้นสูง (จุดคลิก / .ani / .gif)…",
            FullCursorPackLabel = "ชุดเคอร์เซอร์ Windows ครบชุด (กำลังโหลด / ลิงก์ / เลื่อน)",
            SignatureAutoTitle = "ใช้ไอเท็มประจำตัวของสัตว์เลี้ยงอัตโนมัติ",
            SignatureAutoBadge = "อัตโนมัติ",
            LaserTrailLabel = "เส้นแสงเลเซอร์",
            ToyReactionLabel = "ตอบสนองของเล่น",
            CursorDialogTitle = "เลือกไฟล์เคอร์เซอร์ (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "ตัวแก้ไขชุดเคอร์เซอร์และจุดคลิก (Hotspot)",
            CursorEditorPickBtn = "เลือกไฟล์ (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "สร้างสถานะอื่นอัตโนมัติจากเคอร์เซอร์หลัก",
            CursorEditorClearRole = "ล้างรายการนี้",
            CursorEditorResetAll = "รีเซ็ตทั้งหมด",
            CursorEditorHotspotAuto = "อัตโนมัติ",
            CursorEditorHotspotHint = "คลิกหรือลากบนตารางขยาย 6× เพื่อตั้งตำแหน่งพิกเซลจุดคลิกให้แม่นยำ",
            CursorEditorApply = "นำไปใช้",
            CursorEditorCancel = "ยกเลิก",
            CursorEditorAutoDesc = "สร้างอัตโนมัติให้เข้าชุด (ไม่ได้ระบุไฟล์แยก)",
            CursorEditorErrSize = "ไฟล์เคอร์เซอร์มีขนาดเกินขีดจำกัด 4 MB",
            CursorEditorErrDecode = "ไม่สามารถอ่านไฟล์เคอร์เซอร์หรือรูปภาพที่เลือกได้",
            CursorRoleNames = new[] { "ปกติ", "โหลดเบื้องหลัง", "ไม่ว่าง", "ลิงก์", "ข้อความ", "เลื่อน" },
            CursorOnlyBtn = "เฉพาะเคอร์เซอร์",
            CursorOnlyShowBtn = "แสดงสัตว์เลี้ยง",
            CursorOnlyToggle = "ซ่อนสัตว์เลี้ยง คงไว้เฉพาะเคอร์เซอร์",
            CursorOnlyNote = "ซ่อนสัตว์เลี้ยง · ใช้เคอร์เซอร์อยู่",
            ThrowYarnBtn = "โยนไหมพรม",
            PutYarnBtn = "เก็บไหมพรม",
            ShowBonesChip = "กระดูก 3D",
            MenuOpen = "เปิดสตูดิโอ",
            MenuCharacters = "ตัวละคร 3D",
            MenuFishCursor = "เคอร์เซอร์ปลาแห้ง",
            MenuCursorOnly = "ซ่อนสัตว์เลี้ยง (คงเคอร์เซอร์)",
            MenuThrowYarn = "โยนลูกบอลไหมพรม",
            MenuPutYarn = "เก็บลูกบอลไหมพรม",
            MenuPause = "หยุดชั่วคราวทั้งหมด",
            MenuQuit = "ออกจาก MyCursorPet 3D",
            MenuStateOn = "เปิด",
            MenuStateOff = "ปิด",
            MenuCustomizeBtn = "เปิดสตูดิโอ",
            VolumeSection = "ระดับเสียงเอฟเฟกต์",
            SoundToggleLabel = "เสียงเอฟเฟกต์",
            OpacitySection = "ความทึบสัตว์เลี้ยง",
            YarnLabel = "แสดงไหมพรมตอนลาก",
            CaptureHideLabel = "ซ่อนตอนจับภาพ/อัดจอ",
            HideTypingLabel = "จางลงขณะพิมพ์",
            HideFullscreenLabel = "ซ่อนเมื่อเต็มจอ",
            ShrinkMenuLabel = "ย่อขนาดใกล้เมนู",
            AllowSleepLabel = "งีบหลับเมื่อว่าง",
            AvoidTextLabel = "หลบไม่บังข้อความ",
            FindSpaceLabel = "ยืนในพื้นที่ว่าง",
            ReactSystemLabel = "ตอบสนองระบบ",
            StartLoginLabel = "เปิดพร้อม Windows",
            LanguageSection = "ภาษาของโปรแกรม",
            Pause = "หยุดชั่วคราว",
            Resume = "เล่นต่อ",
            Quit = "ออก",
            Mute = "ปิดเสียง",
            Timeout = "เริ่มต้นทำงานเกินเวลา",
            RunningNote = "3D สด VSync · GPU D3D11",
            PausedNote = "หยุดชั่วคราว",
            GroupNames = new[] { "แมว (8)", "Chiikawa (8)", "เรื่องลับแก๊งขนฟู (8)", "ฮีโร่ (12)", "สัตว์ป่า (6)" },
            GroupShortNames = new[] { "แมว", "Chiikawa", "สัตว์เลี้ยง", "ฮีโร่", "สัตว์ป่า" },
            Coats = new[]
            {
                "แมวดำ", "แมวส้มลาย", "แมวขาว · หัวใจ", "แมวสามสี", "แมวลายเงิน", "แมวลายสลิด", "แมววิเชียรมาศ", "แมวซานต้า",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (สายฟ้า)", "Emberfox (ไฟ)", "Frostbun (น้ำแข็ง)", "Bouldor (แผ่นดินไหว)", "Duskclaw (เงา)", "Novahound (ดวงดาว)",
                "จิ้งจอกแดง", "แพนด้าแดง", "ปูปะการัง", "โกลเด้นรีทรีฟเวอร์", "คาปิบาราเซน", "เพนกวินจักรพรรดิ",
                "Tideguin (น้ำ)", "Bloompan (บุปผา)", "Galewolf (วายุ)", "Solalion (สุริยะ)", "Pulsechip (คลื่นเสียง)", "Prismbara (ผลึกแก้ว)"
            },
            Cursors = new[]
            {
                "ค่าเริ่มต้นระบบ", "จุดเลเซอร์", "ปลาแห้ง", "ลูกไหมพรม", "ขนนกของเล่น", "หนูผ้า", "จุดจิ๋ว", "รูปกำหนดเอง",
                "ประจำตัวละคร", "ดาบนักรบ", "หนังสือนิทาน", "ลูกพีชชมพู", "แคร์รอตสด", "รอยอุ้งเท้า"
            },
            PropNames = new[]
            {
                "ปลาแห้ง", "ลูกกวาดไม้เท้า", "ซาซูมาตะชมพู", "ซาซูมาตะฟ้า", "คทาอุซางิ",
                "ลูกพีชชมพู", "ดาบนักรบ", "เครื่องดื่มฟองนุ่ม", "ชามราเมง", "หนังสือนิทาน",
                "แคร์รอตกุญแจ", "ลูกเทนนิส", "กระดูกชิ้นโต", "หมอนหัวใจ", "น่องไก่ย่าง",
                "ลูกโอ๊ก", "ตะกร้อมือ", "เมล็ดทานตะวัน",
                "สายฟ้าฟาด", "ลูกแก้วไฟ", "ผลึกน้ำแข็ง", "ค้อนแผ่นดินไหว", "หน้ากากเงา", "คทาดวงดาว",
                "เบอร์รีป่า", "หน่อไม้", "หอยมุก", "จานร่อน", "ส้มยูซุทอง", "ปลาซาร์ดีนเงิน",
                "ตรีศูลสมุทร", "พัดซากุระ", "ดาวกระจายวายุ", "โล่สุริยะ", "ไมค์คลื่นเสียง", "ผลึกปริซึม"
            },
            PowerNames = new[] { "อัตโนมัติ", "ปิด", "สายฟ้า", "ไฟ", "น้ำแข็ง", "แผ่นดินไหว", "เงา", "ดวงดาว", "น้ำ", "บุปผา", "วายุ", "สุริยะ", "คลื่นเสียง", "ผลึกแก้ว" },
            IdleToyNames = new[] { "ไม่มี", "สุ่ม", "ไหมพรม", "หนูไขลาน", "ขนนก", "ปลา" },
            ThemeNames = new[] { "อำพันอุ่น", "ไหมแดง", "แมวทอง" },
            ShadingNames = new[] { "3D นุ่มนวล", "เรียบ", "กำมะหยี่" },
            OutlineNames = new[] { "อัตโนมัติ", "สติกเกอร์", "เส้นบาง", "ปิด" },
            CoatVariantNames = new[] { "ต้นฉบับ", "แบบ 1", "แบบ 2" },
            CoatVariantTags = new[] { "ลายลิงซ์", "ดาวหิมะ", "ขาวล้วน", "ลายแวน", "ถุงเท้าขาว", "ดาวหน้าผาก", "หิมะ", "อาทิตย์ตก", "แสงจันทร์", "ทองคำ" },
            ReactionNames = new[] { "ตบเมื่อคลิก", "กลิ้งเมื่อเลื่อน", "เขย่ามึนงง", "ลากไหมพรม", "ปุ่มเพิ่มเสียง", "หมุนตอนโหลด", "กระโจนและดริฟต์", "ท่าตอนว่าง", "เสียงฝีเท้าเบา" },
            Sizes = new[] { "จิ๋ว", "เล็ก", "กลาง", "ใหญ่", "ใหญ่พิเศษ" },
            StudioActions = new[]
            {
                "ล้างหน้า", "นวดอุ้งเท้า", "กระโจนตะครุบ", "ส่งเสียงร้อง",
                "ตบซ้าย", "ตบขวา", "ตบสองข้าง", "ม้วนตัวกลิ้ง",
                "หมุนตัวดีใจ", "มึนล้มกลิ้ง", "งีบหลับ", "บิดขี้เกียจ",
                "เกาหู", "ไล่จับผีเสื้อ", "เล่นของเล่น", "สะดุ้งกระโดด",
                "ตีลังกากลับหลัง", "ดริฟต์เบรก", "ย่องตะครุบ", "วิ่งไล่หาง",
                "ยืนโบกมือ", "จามเสียงดัง", "หาวกว้างสะบัดขน", "นอนหงายท้อง",
                "เต้นฉลอง", "ชะโงกมองขอบ", "ตีกลองบองโก", "ท่าไม้ตาย"
            },
            QuickChips = new[] { "ล้างหน้า", "ของเล่น", "ตบ 3 ที", "กระดูก" }
        },
        // 13: Italian (it)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Clic: menu · Doppio clic: pannello",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Palco 3D dal vivo",
            StageDragHint = "Trascina · Doppio clic reset",
            HotkeyHint = "←/→ animale · 1–6 schede · Spazio zampa · B ossa",
            TabLook = "Animali",
            TabCursor = "Cursore",
            TabActions = "Azioni",
            TabSettings = "Opzioni",
            TabTools = "Strumenti",
            TabSupport = "Sostieni",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (Internazionale)",
            DonateCopyAll = "Copia tutto",
            DonateCopied = "Copiato",
            DonateClickHint = "Fai clic su qualsiasi riga per copiare il valore esatto negli appunti.",
            DonateQrTitle = "VietQR (Vietnam)",
            DonateQrDesc = "Scansiona con qualsiasi app bancaria vietnamita per un bonifico istantaneo 24/7.",
            DonateCopyAcct = "Copia conto",
            DonateSaveQr = "Salva QR…",
            DonateDirectNote = "Bonifico diretto a NGUYEN DUC QUI (VietinBank) · Nessuna commissione.",
            ToolsCapSection = "Cattura schermo, Disegno vettoriale, Fissa e Condividi",
            ToolsProdSection = "Produttività in 1 secondo e Presentazione",
            ToolsCompSection = "Compagno smart e .petpack",
            ToolsHotkeyHint = "Alt + tasto",
            ToolSnip = "Cattura",
            ToolPin = "Fissa",
            ToolHistory = "Cronologia",
            ToolGif = "Reg. GIF",
            ToolCaptureWithPet = "Includi animale negli scatti",
            ToolDropShelf = "Cestino file",
            ToolOcr = "OCR",
            ToolColor = "Colore",
            ToolRuler = "Righello",
            ToolClip = "Appunti",
            ToolLiveDraw = "Disegno live",
            ToolSpotlight = "Riflettore",
            ToolMagnifier = "Lente",
            ToolPresHud = "HUD Tasti",
            ToolStickyNote = "Nota",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Squadra animali",
            ToolMusicDance = "Danza musica",
            ToolEyeRest = "Pausa occhi 20m",
            ToolHydration = "Bevi acqua",
            ToolContextAware = "Contesto IDE/Bat.",
            ToolExportPack = "Esporta .petpack…",
            ToolImportPack = "Importa .petpack…",
            TrayQuickSnip = "Cattura",
            TrayQuickPin = "Fissa",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Nota",
            CoatSection = "Scegli personaggio 3D (42)",
            RandomCoat = "Casuale",
            SizeSection = "Dimensione animale",
            PowerSection = "Superpoteri GPU",
            IdleToySection = "Gioco in pausa",
            ThemeSection = "Tema dello studio",
            ActionTabBasic = "Classiche (16)",
            ActionTabAdvanced = "Avanzate 3D (12)",
            ActionTabTriggers = "Reazioni (9)",
            BongoOnTypeLabel = "Digita insieme a te",
            BlockedByTyping = "Disattivo mentre digita con te", BlockedByHiddenPet = "Animale nascosto",
            LookPatternLabel = "Motivo",
            LookFurLabel = "Pelo",
            LookMarkLabel = "Segni",
            LookEyeLabel = "Occhi",
            LookResetBtn = "Reset",
            ReactionsResetBtn = "Attiva tutto",
            ShowcaseBtn = "Vetrina",
            SafeClearanceLabel = "Libera punto clic",
            MarkerStyleLabel = "Segno:",
            SettingsPageGeneral = "Generali",
            SettingsPageHotkeys = "Tasti",
            SettingsPageLanguages = "Lingua",
            LangSearchPlaceholder = "Cerca lingua (Việt, 日本語, it…)",
            LangSearchNoResult = "Nessuna lingua trovata",
            LangSearchClear = "Pulisci",
            LangPickerHint = "Scegli tra 20 lingue…",
            HotkeyZoomLabel = "Zoom lente / dimensione riflettore",
            ToggleHotkeyLabel = "Pausa / riprendi",
            HotkeyRecordPrompt = "Premi tasti… (Esc)",
            HotkeyConflictMsg = "Questa scorciatoia è già in uso. Scegline un'altra con Ctrl o Alt.",
            DropPackOverlay = "Trascina qui .petpack per importare",
            CursorSection = "Oggetti esclusivi e giocattoli",
            CursorSafeNote = "Cambio istantaneo · Ripristino all'uscita",
            CursorImport = "Importa cursore personalizzato (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Importa (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Avanzate (Hotspot / .ani / .gif)…",
            FullCursorPackLabel = "Pacchetto completo Windows (Caricamento / Link / Scorrimento)",
            SignatureAutoTitle = "Segui l'oggetto esclusivo dell'animale",
            SignatureAutoBadge = "Auto",
            LaserTrailLabel = "Scia laser",
            ToyReactionLabel = "Reazione gioco",
            CursorDialogTitle = "Scegli cursore (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Editor pacchetto cursori e punto attivo (Hotspot)",
            CursorEditorPickBtn = "Scegli (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Genera gli altri ruoli dal cursore principale",
            CursorEditorClearRole = "Svuota ruolo",
            CursorEditorResetAll = "Ripristina tutto",
            CursorEditorHotspotAuto = "Auto",
            CursorEditorHotspotHint = "Clicca o trascina sulla griglia ingrandita 6× per fissare il pixel esatto di clic.",
            CursorEditorApply = "Applica",
            CursorEditorCancel = "Annulla",
            CursorEditorAutoDesc = "Generato automaticamente (nessun file assegnato)",
            CursorEditorErrSize = "Il file cursore supera il limite di 4 MB.",
            CursorEditorErrDecode = "Impossibile decodificare il file cursore o immagine.",
            CursorRoleNames = new[] { "Normale", "Sfondo", "Occupato", "Link", "Testo", "Scorri" },
            CursorOnlyBtn = "Solo cursore",
            CursorOnlyShowBtn = "Mostra animale",
            CursorOnlyToggle = "Nascondi animale, mantieni cursore attivo",
            CursorOnlyNote = "Animale nascosto · cursore attivo",
            ThrowYarnBtn = "Lancia gomitolo",
            PutYarnBtn = "Riponi gomitolo",
            ShowBonesChip = "Ossa 3D",
            MenuOpen = "Apri studio",
            MenuCharacters = "Personaggi 3D",
            MenuFishCursor = "Cursore pesce",
            MenuCursorOnly = "Nascondi animale (solo cursore)",
            MenuThrowYarn = "Lancia gomitolo di lana",
            MenuPutYarn = "Riponi gomitolo di lana",
            MenuPause = "Metti tutto in pausa",
            MenuQuit = "Esci da MyCursorPet 3D",
            MenuStateOn = "Attivo",
            MenuStateOff = "Spento",
            MenuCustomizeBtn = "Apri studio",
            VolumeSection = "Volume effetti",
            SoundToggleLabel = "Effetti sonori",
            OpacitySection = "Opacità animale",
            YarnLabel = "Gomitolo nel trascino",
            CaptureHideLabel = "Nascondi in cattura",
            HideTypingLabel = "Dissolvi digitando",
            HideFullscreenLabel = "Nascondi a schermo intero",
            ShrinkMenuLabel = "Riduci vicino ai menu",
            AllowSleepLabel = "Pisolino se inattivo",
            AvoidTextLabel = "Non coprire il testo",
            FindSpaceLabel = "Stai in spazio libero",
            ReactSystemLabel = "Reazioni di sistema",
            StartLoginLabel = "Avvia con Windows",
            LanguageSection = "Lingua interfaccia",
            Pause = "Pausa",
            Resume = "Riprendi",
            Quit = "Esci",
            Mute = "Muto",
            Timeout = "Avvio scaduto",
            RunningNote = "3D live VSync · GPU D3D11",
            PausedNote = "In pausa",
            GroupNames = new[] { "Gatti (8)", "Chiikawa (8)", "Pets (8)", "Eroi (12)", "Selvatici (6)" },
            GroupShortNames = new[] { "Gatti", "Chiikawa", "Pets", "Eroi", "Selvatici" },
            Coats = new[]
            {
                "Gatto Nero", "Tigrato Rosso", "Bianco · Cuore", "Calico", "Tigrato Argento", "Tigrato Grigio", "Siamese", "Gatto Natale",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Fulmine)", "Emberfox (Fuoco)", "Frostbun (Ghiaccio)", "Bouldor (Sisma)", "Duskclaw (Ombra)", "Novahound (Stelle)",
                "Volpe Rossa", "Panda Rosso", "Granchio Corallo", "Golden Retriever", "Capibara Zen", "Pinguino Imperatore",
                "Tideguin (Acqua)", "Bloompan (Flora)", "Galewolf (Vento)", "Solalion (Sole)", "Pulsechip (Suono)", "Prismbara (Cristallo)"
            },
            Cursors = new[]
            {
                "Predefinito", "Punto laser", "Pesce secco", "Gomitolo", "Piuma gioco", "Topolino", "Mini punto", "Immagine tua",
                "Oggetto suo", "Spada guerriera", "Libro antico", "Pesca rosa", "Carota fresca", "Zampina"
            },
            PropNames = new[]
            {
                "Pesce secco", "Bastoncino dolce", "Sasumata rosa", "Sasumata blu", "Bastone Usagi",
                "Pesca rosa", "Spada guerriera", "Bibita schiumosa", "Ciotola ramen", "Libro antico",
                "Carota chiave", "Palla tennis", "Osso grande", "Cuscino cuore", "Pollo arrosto",
                "Ghianda", "Frusta cucina", "Seme girasole",
                "Saetta elettrica", "Sfera di fuoco", "Cristallo ghiaccio", "Martello sismico", "Maschera ombra", "Bacchetta stelle",
                "Bacca bosco", "Germoglio bambù", "Conchiglia perla", "Frisbee", "Yuzu dorato", "Sardina argento",
                "Tridente marino", "Ventaglio fiori", "Shuriken vento", "Scudo solare", "Microfono sonico", "Cristallo prisma"
            },
            PowerNames = new[] { "Auto", "Off", "Fulmine", "Fuoco", "Ghiaccio", "Sisma", "Ombra", "Stelle", "Acqua", "Flora", "Vento", "Sole", "Suono", "Cristallo" },
            IdleToyNames = new[] { "Nessuno", "Sorpresa", "Gomitolo", "Topolino", "Piuma", "Pesce" },
            ThemeNames = new[] { "Ambra calda", "Lana rossa", "Gatto d'oro" },
            ShadingNames = new[] { "3D Morbido", "Piatto", "Velluto" },
            OutlineNames = new[] { "Auto", "Adesivo", "Sottile", "Off" },
            CoatVariantNames = new[] { "Originale", "Variante 1", "Variante 2" },
            CoatVariantTags = new[] { "Lynx", "Stella", "Neve pura", "Van turco", "Calzini", "Stella", "Inverno", "Tramonto", "Chiaro luna", "Dorato" },
            ReactionNames = new[] { "Zampata clic", "Capriola scroll", "Scossa vertigine", "Lana trascino", "Tasti volume", "Giro occupato", "Balzo e drift", "Tick in pausa", "Passi morbidi" },
            Sizes = new[] { "Minuscolo", "Piccolo", "Medio", "Grande", "Extra" },
            StudioActions = new[]
            {
                "Lavarsi muso", "Impastare", "Balzo caccia", "Verso",
                "Zampa sinistra", "Zampa destra", "Due zampe", "Capriola",
                "Giro felice", "Caduta stordita", "Pisolino", "Stiracchiarsi",
                "Gratta orecchio", "Caccia farfalla", "Gioca gioco", "Salto spavento",
                "Salto indietro", "Drift turbo", "Agguato furtivo", "Insegui coda",
                "Saluta in piedi", "Starnuto forte", "Sbadiglio", "Pancia in su",
                "Danza vittoria", "Sbircia bordo", "Zampe bongo", "Mossa firma"
            },
            QuickChips = new[] { "Lavati", "Gioca", "3 zampe", "Ossa" }
        },
        // 14: Turkish (tr)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Tıkla: menü · Çift tıkla: stüdyo",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Canlı 3D Sahne",
            StageDragHint = "Sürükle · Çift tık sıfırla",
            HotkeyHint = "←/→ karakter · 1–6 sekme · Boşluk pati · B kemik",
            TabLook = "Karakter",
            TabCursor = "İmleç",
            TabActions = "Hareket",
            TabSettings = "Ayarlar",
            TabTools = "Araçlar",
            TabSupport = "Destek",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (Uluslararası)",
            DonateCopyAll = "Hepsini kopyala",
            DonateCopied = "Kopyalandı",
            DonateClickHint = "Değeri panoya tam olarak kopyalamak için herhangi bir satıra tıklayın.",
            DonateQrTitle = "VietQR (Vietnam)",
            DonateQrDesc = "7/24 anında transfer için herhangi bir Vietnam banka uygulamasıyla tarayın.",
            DonateCopyAcct = "Hesabı kop.",
            DonateSaveQr = "QR Kaydet…",
            DonateDirectNote = "NGUYEN DUC QUI (VietinBank) hesabına doğrudan transfer · Platform kesintisi yok.",
            ToolsCapSection = "Ekran Görüntüsü, Vektör Çizim, Sabitle ve Paylaş",
            ToolsProdSection = "1 Saniyelik Verimlilik ve Sunum",
            ToolsCompSection = "Akıllı Eşlikçi ve .petpack",
            ToolsHotkeyHint = "Alt + tuş",
            ToolSnip = "Kırp",
            ToolPin = "Sabitle",
            ToolHistory = "Geçmiş",
            ToolGif = "GIF Kayıt",
            ToolCaptureWithPet = "Kırpmaya karakteri dahil et",
            ToolDropShelf = "Dosya Sepeti",
            ToolOcr = "OCR",
            ToolColor = "Renk",
            ToolRuler = "Cetvel",
            ToolClip = "Pano",
            ToolLiveDraw = "Canlı Çizim",
            ToolSpotlight = "Spot Işığı",
            ToolMagnifier = "Büyüteç",
            ToolPresHud = "Tuş/Tık HUD",
            ToolStickyNote = "Not",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Eşlikçi ekibi",
            ToolMusicDance = "Müzik dansı",
            ToolEyeRest = "20dk göz molası",
            ToolHydration = "Su uyarısı",
            ToolContextAware = "IDE/Pil Algıla",
            ToolExportPack = ".petpack Dışa Aktar…",
            ToolImportPack = ".petpack İçe Aktar…",
            TrayQuickSnip = "Kırp",
            TrayQuickPin = "Sabitle",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Not",
            CoatSection = "3D Karakter Seç (42)",
            RandomCoat = "Rastgele",
            SizeSection = "Karakter Boyutu",
            PowerSection = "GPU Süper Güçler",
            IdleToySection = "Boştayken Oyuncak",
            ThemeSection = "Stüdyo Teması",
            ActionTabBasic = "Klasik (16)",
            ActionTabAdvanced = "Gelişmiş 3D (12)",
            ActionTabTriggers = "Tetikleyici (9)",
            BongoOnTypeLabel = "Seninle birlikte yazar",
            BlockedByTyping = "Birlikte yazma açıkken devre dışı", BlockedByHiddenPet = "Karakter gizli",
            LookPatternLabel = "Desen",
            LookFurLabel = "Kürk",
            LookMarkLabel = "Desen r.",
            LookEyeLabel = "Göz",
            LookResetBtn = "Sıfırla",
            ReactionsResetBtn = "Tümünü Aç",
            ShowcaseBtn = "Gösteri",
            SafeClearanceLabel = "Tıklama noktasını boş bırak",
            MarkerStyleLabel = "İşaret:",
            SettingsPageGeneral = "Genel",
            SettingsPageHotkeys = "Kısayol",
            SettingsPageLanguages = "Dil",
            LangSearchPlaceholder = "Dil ara (Việt, 日本語, tr…)",
            LangSearchNoResult = "Dil bulunamadı",
            LangSearchClear = "Temizle",
            LangPickerHint = "20 dil arasından seç…",
            HotkeyZoomLabel = "Büyüteç yakınlaştırma / spot boyutu",
            ToggleHotkeyLabel = "Duraklat / sürdür",
            HotkeyRecordPrompt = "Tuşlara bas… (Esc)",
            HotkeyConflictMsg = "Bu kısayol zaten kullanılıyor. Ctrl veya Alt ile başka bir kısayol seçin.",
            DropPackOverlay = "İçe aktarmak için .petpack bırakın",
            CursorSection = "Özel Eşyalar ve İmleç Oyuncakları",
            CursorSafeNote = "Anında değişir · Çıkışta otomatik sıfırlanır",
            CursorImport = "Özel İmleç İçe Aktar (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "İçe Aktar (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Gelişmiş (Odak / .ani / .gif)…",
            FullCursorPackLabel = "Tam Windows İmleç Paketi (Yükleme / Bağlantı / Kaydırma)",
            SignatureAutoTitle = "Karakterin özel eşyasını takip et",
            SignatureAutoBadge = "Oto",
            LaserTrailLabel = "Lazer izi",
            ToyReactionLabel = "Oyuncak tepkisi",
            CursorDialogTitle = "Özel İmleç Seç (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Özel İmleç Seti ve Tıklama Noktası (Hotspot)",
            CursorEditorPickBtn = "Seç (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Diğer rolleri ana imleçten otomatik üret",
            CursorEditorClearRole = "Rolü Temizle",
            CursorEditorResetAll = "Tümünü Sıfırla",
            CursorEditorHotspotAuto = "Oto",
            CursorEditorHotspotHint = "Tam tıklama pikselini ayarlamak için 6× ızgarada tıklayın veya sürükleyin.",
            CursorEditorApply = "Uygula",
            CursorEditorCancel = "İptal",
            CursorEditorAutoDesc = "Otomatik üretildi (özel dosya atanmadı)",
            CursorEditorErrSize = "İmleç dosyası 4 MB sınırını aşıyor.",
            CursorEditorErrDecode = "Seçilen imleç veya görsel dosyası okunamadı.",
            CursorRoleNames = new[] { "Normal", "Arka plan", "Meşgul", "Bağlantı", "Metin", "Kaydır" },
            CursorOnlyBtn = "Sadece İmleç",
            CursorOnlyShowBtn = "Karakteri Göster",
            CursorOnlyToggle = "Karakteri gizle, aktif imleci koru",
            CursorOnlyNote = "Karakter gizli · imleç aktif",
            ThrowYarnBtn = "Yün Yumağı At",
            PutYarnBtn = "Yumağı Kaldır",
            ShowBonesChip = "3D Kemik",
            MenuOpen = "Stüdyoyu Aç",
            MenuCharacters = "3D Karakterler",
            MenuFishCursor = "Balık İmleci",
            MenuCursorOnly = "Karakteri Gizle (Sadece İmleç)",
            MenuThrowYarn = "Yün Yumağı At",
            MenuPutYarn = "Yün Yumağını Kaldır",
            MenuPause = "Tümünü Duraklat",
            MenuQuit = "MyCursorPet 3D'den Çık",
            MenuStateOn = "Açık",
            MenuStateOff = "Kapalı",
            MenuCustomizeBtn = "Stüdyoyu Aç",
            VolumeSection = "Efekt Sesi",
            SoundToggleLabel = "Ses Efektleri",
            OpacitySection = "Opaklık",
            YarnLabel = "Sürüklerken yün yumağı",
            CaptureHideLabel = "Ekran kaydında gizle",
            HideTypingLabel = "Yazarken soluklaş",
            HideFullscreenLabel = "Tam ekranda gizle",
            ShrinkMenuLabel = "Menü yanında küçül",
            AllowSleepLabel = "Boştayken şekerleme",
            AvoidTextLabel = "Metni kapatma",
            FindSpaceLabel = "Boş alanda dur",
            ReactSystemLabel = "Sistem tepkileri",
            StartLoginLabel = "Windows ile başlat",
            LanguageSection = "Arayüz Dili",
            Pause = "Duraklat",
            Resume = "Sürdür",
            Quit = "Çıkış",
            Mute = "Sessiz",
            Timeout = "Başlatma zaman aşımı",
            RunningNote = "Canlı 3D VSync · D3D11 GPU",
            PausedNote = "Duraklatıldı",
            GroupNames = new[] { "Kediler (8)", "Chiikawa (8)", "Evcil Dostlar (8)", "Kahramanlar (12)", "Vahşi (6)" },
            GroupShortNames = new[] { "Kediler", "Chiikawa", "Dostlar", "Kahraman", "Vahşi" },
            Coats = new[]
            {
                "Siyah Kedi", "Sarman Tekir", "Beyaz · Kalp", "Üç Renkli", "Gümüş Tekir", "Gri Tekir", "Siyam", "Noel Kedi",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Şimşek)", "Emberfox (Ateş)", "Frostbun (Buz)", "Bouldor (Deprem)", "Duskclaw (Gölge)", "Novahound (Yıldız)",
                "Kızıl Tilki", "Kızıl Panda", "Mercan Yengeci", "Golden Retriever", "Zen Kapibara", "İmparator Penguen",
                "Tideguin (Su)", "Bloompan (Doğa)", "Galewolf (Rüzgar)", "Solalion (Güneş)", "Pulsechip (Ses)", "Prismbara (Kristal)"
            },
            Cursors = new[]
            {
                "Sistem Varsayılanı", "Lazer Nokta", "Kuru Balık", "Yün Yumağı", "Tüy Oyuncak", "Kumaş Fare", "Mini Nokta", "Özel Görsel",
                "Karakter Eşyası", "Savaşçı Kılıcı", "Masal Kitabı", "Pembe Şeftali", "Taze Havuç", "Pati İzi"
            },
            PropNames = new[]
            {
                "Kuru Balık", "Şeker Baston", "Pembe Sasumata", "Mavi Sasumata", "Usagi Asası",
                "Pembe Şeftali", "Savaşçı Kılıcı", "Köpüklü İçecek", "Ramen Kasesi", "Masal Kitabı",
                "Anahtar Havuç", "Tenis Topu", "Büyük Kemik", "Kalp Yastık", "Kızarmış Tavuk",
                "Meşe Palamudu", "Çırpıcı", "Ayçekirdeği",
                "Şimşek Oku", "Ateş Küresi", "Buz Kristali", "Deprem Çekici", "Gölge Maskesi", "Yıldız Asası",
                "Orman Meyvesi", "Bambu Filizi", "İnci Kabuğu", "Frizbi", "Altın Yuzu", "Gümüş Sardalya",
                "Su Üçdişlisi", "Kiraz Yelpaze", "Fırtına Şurikeni", "Güneş Kalkanı", "Sonik Mikrofon", "Prizma Kristal"
            },
            PowerNames = new[] { "Oto", "Kapalı", "Şimşek", "Ateş", "Buz", "Deprem", "Gölge", "Yıldız", "Su", "Doğa", "Rüzgar", "Güneş", "Ses", "Kristal" },
            IdleToyNames = new[] { "Yok", "Sürpriz", "Yumak", "Fare", "Tüy", "Balık" },
            ThemeNames = new[] { "Sıcak Kehribar", "Kırmızı Yün", "Altın Kedi" },
            ShadingNames = new[] { "Yumuşak 3D", "Düz", "Kadife" },
            OutlineNames = new[] { "Oto", "Etiket", "İnce", "Yok" },
            CoatVariantNames = new[] { "Orijinal", "Desen 1", "Desen 2" },
            CoatVariantTags = new[] { "Lynx", "Yıldız", "Saf Kar", "Van Kedisi", "Beyaz Pati", "Alın Yıldız", "Kış Karı", "Gün Batımı", "Ay Işığı", "Altın" },
            ReactionNames = new[] { "Tık Patisi", "Teker Taklası", "Salla Başdön", "Yün Sürükle", "Ses Tuşları", "Meşgul Dönüş", "Atıl & Drift", "Boş Halleri", "Yumuşak Adım" },
            Sizes = new[] { "Minik", "Küçük", "Orta", "Büyük", "Dev" },
            StudioActions = new[]
            {
                "Yüz Yıkama", "Yoğurma", "Av Sıçrayışı", "Seslenme",
                "Sol Pati", "Sağ Pati", "Çift Pati", "Yuvarlanma",
                "Mutlu Dönüş", "Baş Dönmesi", "Şekerleme", "Gerinme",
                "Kulak Kaşı", "Kelebek Kovala", "Oyuncak Oyna", "Ürkme Zıplama",
                "Ters Takla", "Güçlü Drift", "Sessiz Pusu", "Kuyruk Kovala",
                "El Sallama", "Büyük Hapşırık", "Büyük Esneme", "Göbek Açma",
                "Zafer Dansı", "Kenardan Bak", "Bongo Patisi", "Özel Hareket"
            },
            QuickChips = new[] { "Yıkan", "Oyna", "3 Pati", "Kemik" }
        },
        // 15: Polish (pl)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Klik: menu · Podwójny: studio",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Scena 3D",
            StageDragHint = "Obrót · 2× reset",
            HotkeyHint = "←/→ pupil · 1–6 karty · Spacja łapka · B kości",
            TabLook = "Pupile",
            TabCursor = "Kursor",
            TabActions = "Akcje",
            TabSettings = "Opcje",
            TabTools = "Narzędzia",
            TabSupport = "Wsparcie",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (Międzynar.)",
            DonateCopyAll = "Kopiuj całość",
            DonateCopied = "Skopiowano",
            DonateClickHint = "Kliknij dowolny wiersz, aby skopiować dokładną wartość do schowka.",
            DonateQrTitle = "VietQR (Wietnam)",
            DonateQrDesc = "Zeskanuj dowolną aplikacją bankową w Wietnamie, aby przelać natychmiast 24/7.",
            DonateCopyAcct = "Kopiuj nr",
            DonateSaveQr = "Zapisz QR…",
            DonateDirectNote = "Bezpośredni przelew do NGUYEN DUC QUI (VietinBank) · Bez prowizji platformy.",
            ToolsCapSection = "Zrzut ekranu, Rysunek, Przypinanie i Udostępnianie",
            ToolsProdSection = "Produktywność w 1 sekundę i Prezentacja",
            ToolsCompSection = "Sprytny towarzysz i .petpack",
            ToolsHotkeyHint = "Alt + klawisz",
            ToolSnip = "Wycinek",
            ToolPin = "Przypnij",
            ToolHistory = "Historia",
            ToolGif = "Nagraj GIF",
            ToolCaptureWithPet = "Uwzględnij pupila w zrzutach",
            ToolDropShelf = "Koszyk plików",
            ToolOcr = "OCR",
            ToolColor = "Kolor",
            ToolRuler = "Linijka",
            ToolClip = "Schowek",
            ToolLiveDraw = "Rysuj ekran",
            ToolSpotlight = "Reflektor",
            ToolMagnifier = "Lupa",
            ToolPresHud = "HUD Klawiszy",
            ToolStickyNote = "Notatka",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Zespół pupili",
            ToolMusicDance = "Taniec muzyczny",
            ToolEyeRest = "Przerwa 20m",
            ToolHydration = "Wypij wodę",
            ToolContextAware = "Kontekst IDE/Bat.",
            ToolExportPack = "Eksportuj .petpack…",
            ToolImportPack = "Importuj .petpack…",
            TrayQuickSnip = "Wycinek",
            TrayQuickPin = "Przypnij",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Notatka",
            CoatSection = "Wybierz postać 3D (42)",
            RandomCoat = "Losuj",
            SizeSection = "Rozmiar pupila",
            PowerSection = "Supermoce GPU",
            IdleToySection = "Zabawka w bezczynności",
            ThemeSection = "Motyw studia",
            ActionTabBasic = "Klasyczne (16)",
            ActionTabAdvanced = "Zaawans. 3D (12)",
            ActionTabTriggers = "Reakcje (9)",
            BongoOnTypeLabel = "Pisze na klawiaturze z Tobą",
            BlockedByTyping = "Wyłączone podczas wspólnego pisania", BlockedByHiddenPet = "Pupil jest ukryty",
            LookPatternLabel = "Wzór",
            LookFurLabel = "Futro",
            LookMarkLabel = "Pręgi",
            LookEyeLabel = "Oczy",
            LookResetBtn = "Reset",
            ReactionsResetBtn = "Włącz wszystkie",
            ShowcaseBtn = "Pokaz",
            SafeClearanceLabel = "Omijaj punkt kliknięcia",
            MarkerStyleLabel = "Znacznik:",
            SettingsPageGeneral = "Ogólne",
            SettingsPageHotkeys = "Skróty",
            SettingsPageLanguages = "Język",
            LangSearchPlaceholder = "Szukaj języka (Việt, 日本語, pl…)",
            LangSearchNoResult = "Nie znaleziono języka",
            LangSearchClear = "Wyczyść",
            LangPickerHint = "Wybierz z 20 języków…",
            HotkeyZoomLabel = "Powiększenie lupy / rozmiar reflektora",
            ToggleHotkeyLabel = "Pauza / wznów",
            HotkeyRecordPrompt = "Naciśnij… (Esc)",
            HotkeyConflictMsg = "Ten skrót jest już zajęty. Wybierz inny z Ctrl lub Alt.",
            DropPackOverlay = "Upuść plik .petpack, aby zaimportować",
            CursorSection = "Przedmioty postaci i zabawki kursora",
            CursorSafeNote = "Natychmiastowa zmiana · Przywracane przy wyjściu",
            CursorImport = "Importuj własny kursor (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Importuj (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Zaawansowane (Hotspot / .ani / .gif)…",
            FullCursorPackLabel = "Pełny zestaw Windows (Ładowanie / Link / Przewijanie)",
            SignatureAutoTitle = "Automatyczny przedmiot przypisany do pupila",
            SignatureAutoBadge = "Auto",
            LaserTrailLabel = "Smuga lasera",
            ToyReactionLabel = "Reakcja na zabawkę",
            CursorDialogTitle = "Wybierz plik kursora (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Edytor zestawu kursorów i punktu kliknięcia",
            CursorEditorPickBtn = "Wybierz (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Wygeneruj pozostałe role z kursora głównego",
            CursorEditorClearRole = "Wyczyść rolę",
            CursorEditorResetAll = "Resetuj wszystko",
            CursorEditorHotspotAuto = "Auto",
            CursorEditorHotspotHint = "Kliknij lub przeciągnij na siatce 6×, aby ustawić dokładny piksel kliknięcia.",
            CursorEditorApply = "Zastosuj",
            CursorEditorCancel = "Anuluj",
            CursorEditorAutoDesc = "Wygenerowano automatycznie (brak własnego pliku)",
            CursorEditorErrSize = "Plik kursora przekracza limit 4 MB.",
            CursorEditorErrDecode = "Nie udało się odczytać wybranego pliku kursora lub obrazu.",
            CursorRoleNames = new[] { "Normalny", "W tle", "Zajęty", "Link", "Tekst", "Przewijanie" },
            CursorOnlyBtn = "Tylko kursor",
            CursorOnlyShowBtn = "Pokaż pupila",
            CursorOnlyToggle = "Ukryj pupila, zostaw wybrany kursor",
            CursorOnlyNote = "Pupil ukryty · kursor aktywny",
            ThrowYarnBtn = "Rzuć włóczkę",
            PutYarnBtn = "Schowaj włóczkę",
            ShowBonesChip = "Kości 3D",
            MenuOpen = "Otwórz studio",
            MenuCharacters = "Postacie 3D",
            MenuFishCursor = "Kursor rybka",
            MenuCursorOnly = "Ukryj pupila (tylko kursor)",
            MenuThrowYarn = "Rzuć kłębek włóczki",
            MenuPutYarn = "Schowaj kłębek włóczki",
            MenuPause = "Wstrzymaj wszystko",
            MenuQuit = "Zamknij MyCursorPet 3D",
            MenuStateOn = "Wł.",
            MenuStateOff = "Wył.",
            MenuCustomizeBtn = "Otwórz studio",
            VolumeSection = "Głośność efektów",
            SoundToggleLabel = "Efekty dźwiękowe",
            OpacitySection = "Krycie pupila",
            YarnLabel = "Włóczka przy przeciąganiu",
            CaptureHideLabel = "Ukryj przy zrzutach",
            HideTypingLabel = "Przygaś podczas pisania",
            HideFullscreenLabel = "Ukryj na pełnym ekranie",
            ShrinkMenuLabel = "Zmniejsz obok menu",
            AllowSleepLabel = "Drzemka w bezczynności",
            AvoidTextLabel = "Nie zasłaniaj tekstu",
            FindSpaceLabel = "Stań w wolnym miejscu",
            ReactSystemLabel = "Reakcje systemowe",
            StartLoginLabel = "Uruchamiaj z Windows",
            LanguageSection = "Język interfejsu",
            Pause = "Pauza",
            Resume = "Wznów",
            Quit = "Zamknij",
            Mute = "Wycisz",
            Timeout = "Przekroczono czas uruchomienia",
            RunningNote = "3D na żywo VSync · GPU D3D11",
            PausedNote = "Wstrzymano",
            GroupNames = new[] { "Koty (8)", "Chiikawa (8)", "Zwierzaki (8)", "Bohaterowie (12)", "Dzikie (6)" },
            GroupShortNames = new[] { "Koty", "Chiikawa", "Zwierzaki", "Bohater", "Dzikie" },
            Coats = new[]
            {
                "Czarny Kot", "Rudy Pręgowany", "Biały · Serce", "Trikolor", "Srebrny Pręgowany", "Szary Pręgowany", "Syjamski", "Kot Mikołaj",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Piorun)", "Emberfox (Ogień)", "Frostbun (Lód)", "Bouldor (Wstrząs)", "Duskclaw (Cień)", "Novahound (Gwiazdy)",
                "Lis Rudy", "Panda Mała", "Krab Koralowy", "Golden Retriever", "Kapibara Zen", "Pingwin Cesarski",
                "Tideguin (Woda)", "Bloompan (Flora)", "Galewolf (Wiatr)", "Solalion (Słońce)", "Pulsechip (Dźwięk)", "Prismbara (Kryształ)"
            },
            Cursors = new[]
            {
                "Domyślny", "Punkt lasera", "Suszona rybka", "Kłębek włóczki", "Piórko", "Myszka z filcu", "Mini kropka", "Własny obraz",
                "Przedmiot pupila", "Miecz wojownika", "Stara księga", "Różowa brzoskwinia", "Marchewka", "Ślad łapki"
            },
            PropNames = new[]
            {
                "Suszona rybka", "Laska cukrowa", "Różowa sasumata", "Niebieska sasumata", "Laska Usagi",
                "Różowa brzoskwinia", "Miecz wojownika", "Napój z pianką", "Miska ramenu", "Stara księga",
                "Marchewka-klucz", "Piłka tenisowa", "Duża kość", "Poduszka serce", "Pieczony kurczak",
                "Żołądź", "Trzepaczka", "Ziarno słonecznika",
                "Błyskawica", "Kula ognia", "Kryształ lodu", "Młot wstrząsów", "Maska cienia", "Różdżka gwiazd",
                "Leśna jagoda", "Pęd bambusa", "Muszla perłowa", "Frisbee", "Złote yuzu", "Srebrna rybka",
                "Trójząb fal", "Wachlarz sakury", "Shuriken wiatru", "Tarcza słońca", "Mikrofon soniczny", "Kryształ pryzmatu"
            },
            PowerNames = new[] { "Auto", "Wył.", "Piorun", "Ogień", "Lód", "Wstrząs", "Cień", "Gwiazdy", "Woda", "Flora", "Wiatr", "Słońce", "Dźwięk", "Kryształ" },
            IdleToyNames = new[] { "Brak", "Losowa", "Włóczka", "Myszka", "Piórko", "Rybka" },
            ThemeNames = new[] { "Ciepły bursztyn", "Czerwona włóczka", "Złoty kot" },
            ShadingNames = new[] { "Miękkie 3D", "Płaskie", "Aksamit" },
            OutlineNames = new[] { "Auto", "Naklejka", "Cienki", "Brak" },
            CoatVariantNames = new[] { "Oryginał", "Wzór 1", "Wzór 2" },
            CoatVariantTags = new[] { "Lynx", "Gwiazda", "Śnieżny", "Van", "Skarpetki", "Gwiazdka", "Zima", "Zachód", "Księżyc", "Złoty" },
            ReactionNames = new[] { "Pacnięcie klikiem", "Przewrót kółkiem", "Zawrót potrząś.", "Włóczka ciągnięta", "Klawisze głośn.", "Obrót zajęty", "Skok i drift", "Psoty w spoczynku", "Ciche kroki" },
            Sizes = new[] { "Malutki", "Mały", "Średni", "Duży", "Ogromny" },
            StudioActions = new[]
            {
                "Mycie pyszczka", "Ugniatanie", "Skok łowcy", "Zawołanie",
                "Lewa łapka", "Prawa łapka", "Obie łapki", "Przewrót",
                "Wesoły obrót", "Zawrót głowy", "Drzemka", "Przeciąganie",
                "Drapanie ucha", "Łapanie motyla", "Zabawa zabawką", "Podskok strachu",
                "Salto w tył", "Turbo drift", "Skradanie się", "Gonienie ogona",
                "Machanie łapką", "Wielkie kichnięcie", "Wielkie ziewanie", "Brzuszkiem do góry",
                "Taniec zwycięstwa", "Wyglądanie z brzegu", "Łapki bongo", "Ruch specjalny"
            },
            QuickChips = new[] { "Mycie", "Zabawka", "3 pacnięcia", "Kości" }
        },
        // 16: Dutch (nl)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Klik: menu · Dubbelklik: studio",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Live 3D-podium",
            StageDragHint = "Sleep · Dubbelklik reset",
            HotkeyHint = "←/→ dier · 1–6 tabs · Spatie pootje · B botten",
            TabLook = "Dieren",
            TabCursor = "Cursor",
            TabActions = "Acties",
            TabSettings = "Opties",
            TabTools = "Gereedschap",
            TabSupport = "Steun",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (Internationaal)",
            DonateCopyAll = "Alles kopiëren",
            DonateCopied = "Gekopieerd",
            DonateClickHint = "Klik op een regel om de exacte waarde naar het klembord te kopiëren.",
            DonateQrTitle = "VietQR (Vietnam)",
            DonateQrDesc = "Scan met elke Vietnamese bank-app voor directe 24/7 overboeking.",
            DonateCopyAcct = "Kopieer rek.",
            DonateSaveQr = "QR opslaan…",
            DonateDirectNote = "Directe overboeking naar NGUYEN DUC QUI (VietinBank) · Zonder platformkosten.",
            ToolsCapSection = "Schermafbeelding, Vectortekenen, Vastpinnen & Delen",
            ToolsProdSection = "1-Seconde Productiviteit & Presentatie",
            ToolsCompSection = "Slimme Metgezel & .petpack",
            ToolsHotkeyHint = "Alt + toets",
            ToolSnip = "Knippen",
            ToolPin = "Vastpinnen",
            ToolHistory = "Geschiedenis",
            ToolGif = "GIF opn.",
            ToolCaptureWithPet = "Dier meenemen in opname",
            ToolDropShelf = "Bestandsmandje",
            ToolOcr = "OCR",
            ToolColor = "Kleur",
            ToolRuler = "Liniaal",
            ToolClip = "Klembord",
            ToolLiveDraw = "Live tekenen",
            ToolSpotlight = "Spotlight",
            ToolMagnifier = "Vergrootglas",
            ToolPresHud = "Toets-HUD",
            ToolStickyNote = "Notitie",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Dierenploeg",
            ToolMusicDance = "Muziekdans",
            ToolEyeRest = "Oogpauze 20m",
            ToolHydration = "Waterwekker",
            ToolContextAware = "IDE/Accu AI",
            ToolExportPack = "Exporteer .petpack…",
            ToolImportPack = "Importeer .petpack…",
            TrayQuickSnip = "Knippen",
            TrayQuickPin = "Pin",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Notitie",
            CoatSection = "Kies 3D-personage (42)",
            RandomCoat = "Willekeurig",
            SizeSection = "Grootte huisdier",
            PowerSection = "GPU Superkrachten",
            IdleToySection = "Speelgoed bij rust",
            ThemeSection = "Studio-thema",
            ActionTabBasic = "Klassiek (16)",
            ActionTabAdvanced = "Geavanceerd 3D (12)",
            ActionTabTriggers = "Reacties (9)",
            BongoOnTypeLabel = "Typt met je mee",
            BlockedByTyping = "Uit terwijl het dier meetypt", BlockedByHiddenPet = "Dier is verborgen",
            LookPatternLabel = "Patroon",
            LookFurLabel = "Vacht",
            LookMarkLabel = "Tekening",
            LookEyeLabel = "Ogen",
            LookResetBtn = "Reset",
            ReactionsResetBtn = "Alles aan",
            ShowcaseBtn = "Show",
            SafeClearanceLabel = "Klikpunt vrijhouden",
            MarkerStyleLabel = "Markering:",
            SettingsPageGeneral = "Algemeen",
            SettingsPageHotkeys = "Sneltoetsen",
            SettingsPageLanguages = "Taal",
            LangSearchPlaceholder = "Zoek taal (Việt, 日本語, nl…)",
            LangSearchNoResult = "Geen taal gevonden",
            LangSearchClear = "Wissen",
            LangPickerHint = "Kies uit 20 talen…",
            HotkeyZoomLabel = "Vergrootglas-zoom / spotlight-grootte",
            ToggleHotkeyLabel = "Pauzeren / hervatten",
            HotkeyRecordPrompt = "Druk toetsen… (Esc)",
            HotkeyConflictMsg = "Deze sneltoets is al bezet. Kies een andere met Ctrl of Alt.",
            DropPackOverlay = "Sleep .petpack hierheen om te importeren",
            CursorSection = "Eigen voorwerpen & speeltjes",
            CursorSafeNote = "Direct gewisseld · Herstelt bij afsluiten",
            CursorImport = "Eigen cursor importeren (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Import (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Geavanceerd (Hotspot / .ani / .gif)…",
            FullCursorPackLabel = "Volledig Windows-cursorpakket (Laden / Link / Scrollen)",
            SignatureAutoTitle = "Volg kenmerkend voorwerp van het dier",
            SignatureAutoBadge = "Auto",
            LaserTrailLabel = "Laserspoor",
            ToyReactionLabel = "Speelgoedreactie",
            CursorDialogTitle = "Kies eigen cursor (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Cursorpakket & Klikpunt-editor (Hotspot)",
            CursorEditorPickBtn = "Kies (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Overige rollen automatisch maken uit hoofdcursor",
            CursorEditorClearRole = "Rol wissen",
            CursorEditorResetAll = "Alles resetten",
            CursorEditorHotspotAuto = "Auto",
            CursorEditorHotspotHint = "Klik of sleep op het 6× zoomraster om de exacte klikpixel te bepalen.",
            CursorEditorApply = "Toepassen",
            CursorEditorCancel = "Annuleren",
            CursorEditorAutoDesc = "Automatisch gemaakt (geen eigen bestand)",
            CursorEditorErrSize = "Cursorbestand overschrijdt de limiet van 4 MB.",
            CursorEditorErrDecode = "Kon het gekozen cursor- of afbeeldingsbestand niet lezen.",
            CursorRoleNames = new[] { "Normaal", "Achtergrond", "Bezig", "Link", "Tekst", "Scrollen" },
            CursorOnlyBtn = "Alleen cursor",
            CursorOnlyShowBtn = "Toon dier",
            CursorOnlyToggle = "Dier verbergen, speeltjescursor behouden",
            CursorOnlyNote = "Dier verborgen · cursor actief",
            ThrowYarnBtn = "Gooi wolbol",
            PutYarnBtn = "Berg wolbol op",
            ShowBonesChip = "3D-botten",
            MenuOpen = "Studio openen",
            MenuCharacters = "3D-personages",
            MenuFishCursor = "Vis-cursor",
            MenuCursorOnly = "Dier verbergen (alleen cursor)",
            MenuThrowYarn = "Gooi een bol wol",
            MenuPutYarn = "Berg bol wol op",
            MenuPause = "Alles pauzeren",
            MenuQuit = "MyCursorPet 3D afsluiten",
            MenuStateOn = "Aan",
            MenuStateOff = "Uit",
            MenuCustomizeBtn = "Studio openen",
            VolumeSection = "Geluidsvolume",
            SoundToggleLabel = "Geluidseffecten",
            OpacitySection = "Doorzichtigheid",
            YarnLabel = "Wolbol bij slepen",
            CaptureHideLabel = "Verberg bij opname",
            HideTypingLabel = "Vervagen tijdens typen",
            HideFullscreenLabel = "Verberg in volledig scherm",
            ShrinkMenuLabel = "Verklein nabij menu's",
            AllowSleepLabel = "Dutje bij inactiviteit",
            AvoidTextLabel = "Blijf van tekst af",
            FindSpaceLabel = "Zoek vrije ruimte",
            ReactSystemLabel = "Systeemreacties",
            StartLoginLabel = "Starten met Windows",
            LanguageSection = "Taal van interface",
            Pause = "Pauze",
            Resume = "Hervatten",
            Quit = "Afsluiten",
            Mute = "Dempen",
            Timeout = "Opstarttijd verstreken",
            RunningNote = "Live 3D VSync · D3D11 GPU",
            PausedNote = "Gepauzeerd",
            GroupNames = new[] { "Katten (8)", "Chiikawa (8)", "Huisdieren (8)", "Helden (12)", "Wild (6)" },
            GroupShortNames = new[] { "Katten", "Chiikawa", "Dieren", "Helden", "Wild" },
            Coats = new[]
            {
                "Zwarte Kat", "Rode Cyper", "Wit · Hart", "Lapjeskat", "Zilvercyper", "Grijze Cyper", "Siamees", "Kerstkat",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Bliksem)", "Emberfox (Vuur)", "Frostbun (IJs)", "Bouldor (Beving)", "Duskclaw (Schaduw)", "Novahound (Sterren)",
                "Rode Vos", "Rode Panda", "Koraalkrab", "Golden Retriever", "Zen Capibara", "Keizerspinguïn",
                "Tideguin (Water)", "Bloompan (Flora)", "Galewolf (Wind)", "Solalion (Zon)", "Pulsechip (Geluid)", "Prismbara (Kristal)"
            },
            Cursors = new[]
            {
                "Standaard", "Laserstip", "Gedroogde vis", "Bol wol", "Veerspeeltje", "Stoffen muis", "Ministip", "Eigen beeld",
                "Eigen item", "Krijgerszwaard", "Verhalenboek", "Roze perzik", "Verse wortel", "Pootafdruk"
            },
            PropNames = new[]
            {
                "Gedroogde vis", "Zuurstok", "Roze Sasumata", "Blauwe Sasumata", "Usagi-staf",
                "Roze perzik", "Krijgerszwaard", "Schuimdrank", "Kom ramen", "Verhalenboek",
                "Sleutelwortel", "Tennisbal", "Groot bot", "Roze hartkussen", "Gebraden kip",
                "Eikel", "Garde", "Zonnebloempit",
                "Bliksemschicht", "Vuurbol", "IJskristal", "Bevinghamer", "Schaduwmasker", "Sterrenstaf",
                "Bosbes", "Bamboescheut", "Parelschelp", "Frisbee", "Gouden Yuzu", "Zilversardien",
                "Waterdrietand", "Bloesemwaaier", "Cycloonshuriken", "Zonneschild", "Sonische microfoon", "Prismakristal"
            },
            PowerNames = new[] { "Auto", "Uit", "Bliksem", "Vuur", "IJs", "Beving", "Schaduw", "Sterren", "Water", "Flora", "Wind", "Zon", "Geluid", "Kristal" },
            IdleToyNames = new[] { "Geen", "Verrassing", "Wolbol", "Muis", "Veer", "Vis" },
            ThemeNames = new[] { "Warm Amber", "Rode Wol", "Gouden Kat" },
            ShadingNames = new[] { "Zacht 3D", "Vlak", "Fluweel" },
            OutlineNames = new[] { "Auto", "Sticker", "Dun", "Uit" },
            CoatVariantNames = new[] { "Origineel", "Variant 1", "Variant 2" },
            CoatVariantTags = new[] { "Lynx", "Ster", "Sneeuwwit", "Van-patroon", "Sokjes", "Sterretje", "Winter", "Avondrood", "Maanlicht", "Goud" },
            ReactionNames = new[] { "Klik-tikje", "Scroll-rol", "Schud-duizel", "Sleep-wolbol", "Volumetoets", "Bezig-tol", "Sprong & drift", "Rust-kuren", "Zachte stapjes" },
            Sizes = new[] { "Mini", "Klein", "Middel", "Groot", "XL" },
            StudioActions = new[]
            {
                "Snuit wassen", "Trappelen", "Jachtsprong", "Roepen",
                "Linker poot", "Rechter poot", "Beide poten", "Koprol",
                "Blije draai", "Duizelig vallen", "Dutje doen", "Uitrekken",
                "Oor krabben", "Vlinder vangen", "Spelen", "Schriksprong",
                "Salto achteruit", "Power-drift", "Sluipen", "Staart jagen",
                "Zwaaien", "Grote nies", "Grote gaap", "Buikrol",
                "Zege-dans", "Gluren", "Bongo-pootjes", "Speciale zet"
            },
            QuickChips = new[] { "Wassen", "Spelen", "3 tikjes", "Botten" }
        },
        // 17: Ukrainian (uk)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Клік: меню · Подвійний: студія",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "3D-сцена",
            StageDragHint = "Тягни · 2× скид",
            HotkeyHint = "←/→ тваринка · 1–6 вкладки · Пробіл лапка · B кістки",
            TabLook = "Тваринки",
            TabCursor = "Курсор",
            TabActions = "Дії",
            TabSettings = "Параметри",
            TabTools = "Утиліти",
            TabSupport = "Підтримка",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (Міжнарод.)",
            DonateCopyAll = "Копіювати все",
            DonateCopied = "Скопійовано",
            DonateClickHint = "Натисніть будь-який рядок, щоб точно скопіювати значення в буфер обміну.",
            DonateQrTitle = "VietQR (В'єтнам)",
            DonateQrDesc = "Скануйте будь-яким банківським застосунком В'єтнаму для миттєвого переказу 24/7.",
            DonateCopyAcct = "Коп. рахунок",
            DonateSaveQr = "Зберегти QR…",
            DonateDirectNote = "Прямий переказ на рахунок NGUYEN DUC QUI (VietinBank) · Без комісії платформ.",
            ToolsCapSection = "Знімок екрана, Вектор-малювання, Закріплення та Обмін",
            ToolsProdSection = "Швидка продуктивність і Презентація",
            ToolsCompSection = "Розумний супутник і .petpack",
            ToolsHotkeyHint = "Alt + клавіша",
            ToolSnip = "Знімок",
            ToolPin = "Закріпити",
            ToolHistory = "Історія",
            ToolGif = "Запис GIF",
            ToolCaptureWithPet = "Включати тваринку у знімки",
            ToolDropShelf = "Кошик файлів",
            ToolOcr = "OCR",
            ToolColor = "Піпетка",
            ToolRuler = "Лінійка",
            ToolClip = "Буфер",
            ToolLiveDraw = "Малювання",
            ToolSpotlight = "Прожектор",
            ToolMagnifier = "Лупа",
            ToolPresHud = "HUD Клавіш",
            ToolStickyNote = "Нотатка",
            ToolPomodoro = "Помодоро",
            SquadSettingLabel = "Загін тваринок",
            ToolMusicDance = "Танець під музику",
            ToolEyeRest = "Відпочинок 20хв",
            ToolHydration = "Пити воду",
            ToolContextAware = "Контекст IDE/Бат.",
            ToolExportPack = "Експорт .petpack…",
            ToolImportPack = "Імпорт .petpack…",
            TrayQuickSnip = "Знімок",
            TrayQuickPin = "Закріп",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Нотатка",
            CoatSection = "Оберіть 3D-персонажа (42)",
            RandomCoat = "Випадковий",
            SizeSection = "Розмір тваринки",
            PowerSection = "GPU-суперсили",
            IdleToySection = "Іграшка на дозвіллі",
            ThemeSection = "Тема оформлення",
            ActionTabBasic = "Базові (16)",
            ActionTabAdvanced = "3D-трюки (12)",
            ActionTabTriggers = "Реакції (9)",
            BongoOnTypeLabel = "Друкує разом із вами",
            BlockedByTyping = "Вимкнено під час спільного друку", BlockedByHiddenPet = "Тваринку сховано",
            LookPatternLabel = "Візерунок",
            LookFurLabel = "Хутро",
            LookMarkLabel = "Смуги",
            LookEyeLabel = "Очі",
            LookResetBtn = "Скинути",
            ReactionsResetBtn = "Увімкнути всі",
            ShowcaseBtn = "Показ",
            SafeClearanceLabel = "Не закривати точку кліку",
            MarkerStyleLabel = "Маркер:",
            SettingsPageGeneral = "Загальні",
            SettingsPageHotkeys = "Клавіші",
            SettingsPageLanguages = "Мова",
            LangSearchPlaceholder = "Пошук мови (Việt, 日本語, uk…)",
            LangSearchNoResult = "Мови не знайдено",
            LangSearchClear = "Очистити",
            LangPickerHint = "Обрати з 20 мов…",
            HotkeyZoomLabel = "Збільшення лупи / розмір прожектора",
            ToggleHotkeyLabel = "Пауза / продовжити",
            HotkeyRecordPrompt = "Натисніть… (Esc)",
            HotkeyConflictMsg = "Цю комбінацію вже зайнято. Оберіть іншу з Ctrl або Alt.",
            DropPackOverlay = "Перетягніть .petpack для імпорту",
            CursorSection = "Фірмові предмети та іграшки",
            CursorSafeNote = "Миттєва заміна · Відновлюється при виході",
            CursorImport = "Імпорт власного курсора (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Імпорт (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Додатково (Точка / .ani / .gif)…",
            FullCursorPackLabel = "Повний набір Windows (Завантаження / Посилання / Прокрутка)",
            SignatureAutoTitle = "Автовибір предмета тваринки",
            SignatureAutoBadge = "Авто",
            LaserTrailLabel = "Лазерний слід",
            ToyReactionLabel = "Реакція на іграшку",
            CursorDialogTitle = "Оберіть файл курсора (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Редактор курсорів і точки кліку (Hotspot)",
            CursorEditorPickBtn = "Файл (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Автогенерація інших ролей з основного",
            CursorEditorClearRole = "Очистити роль",
            CursorEditorResetAll = "Скинути все",
            CursorEditorHotspotAuto = "Авто",
            CursorEditorHotspotHint = "Клацніть або потягніть по сітці 6×, щоб задати точний піксель кліку.",
            CursorEditorApply = "Застосувати",
            CursorEditorCancel = "Скасувати",
            CursorEditorAutoDesc = "Створено автоматично (власний файл не задано)",
            CursorEditorErrSize = "Розмір файлу курсора перевищує 4 МБ.",
            CursorEditorErrDecode = "Не вдалося прочитати вибраний файл курсора або зображення.",
            CursorRoleNames = new[] { "Звичайний", "У фоні", "Зайнятий", "Посилання", "Текст", "Прокрутка" },
            CursorOnlyBtn = "Лише курсор",
            CursorOnlyShowBtn = "Показати тваринку",
            CursorOnlyToggle = "Сховати тваринку, залишити курсор",
            CursorOnlyNote = "Тваринку сховано · курсор активний",
            ThrowYarnBtn = "Кинути клубок",
            PutYarnBtn = "Прибрати клубок",
            ShowBonesChip = "3D-кістки",
            MenuOpen = "Відкрити студію",
            MenuCharacters = "3D-персонажі",
            MenuFishCursor = "Курсор-рибка",
            MenuCursorOnly = "Сховати тваринку (лише курсор)",
            MenuThrowYarn = "Кинути клубок ниток",
            MenuPutYarn = "Прибрати клубок ниток",
            MenuPause = "Призупинити все",
            MenuQuit = "Вийти з MyCursorPet 3D",
            MenuStateOn = "Увімк.",
            MenuStateOff = "Вимк.",
            MenuCustomizeBtn = "Відкрити студію",
            VolumeSection = "Гучність ефектів",
            SoundToggleLabel = "Звукові ефекти",
            OpacitySection = "Непрозорість",
            YarnLabel = "Клубок при перетягуванні",
            CaptureHideLabel = "Ховати під час запису",
            HideTypingLabel = "Тьмяніти під час друку",
            HideFullscreenLabel = "Ховати на весь екран",
            ShrinkMenuLabel = "Зменшувати біля меню",
            AllowSleepLabel = "Дрімати в простої",
            AvoidTextLabel = "Не затуляти текст",
            FindSpaceLabel = "Ставати на вільне місце",
            ReactSystemLabel = "Реакції на систему",
            StartLoginLabel = "Запускати з Windows",
            LanguageSection = "Мова інтерфейсу",
            Pause = "Пауза",
            Resume = "Продовжити",
            Quit = "Вихід",
            Mute = "Без звуку",
            Timeout = "Час запуску вичерпано",
            RunningNote = "3D VSync наживо · GPU D3D11",
            PausedNote = "На паузі",
            GroupNames = new[] { "Коти (8)", "Chiikawa (8)", "Секрети тварин (8)", "Герої (12)", "Дикі (6)" },
            GroupShortNames = new[] { "Коти", "Chiikawa", "Тварини", "Герої", "Дикі" },
            Coats = new[]
            {
                "Чорний кіт", "Рудий смугастий", "Білий · Серце", "Триколірний", "Сріблястий", "Сірий смугастий", "Сіамський", "Святковий кіт",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Блискавка)", "Emberfox (Вогонь)", "Frostbun (Лід)", "Bouldor (Трус)", "Duskclaw (Тінь)", "Novahound (Зірки)",
                "Руда лисиця", "Червона панда", "Кораловий краб", "Золотистий ретривер", "Дзен-капібара", "Імператорський пінгвін",
                "Tideguin (Вода)", "Bloompan (Квіти)", "Galewolf (Вітер)", "Solalion (Сонце)", "Pulsechip (Звук)", "Prismbara (Кристал)"
            },
            Cursors = new[]
            {
                "Системний", "Лазерна крапка", "Сушена рибка", "Клубок ниток", "Пір'їнка", "Іграшка-мишка", "Міні-крапка", "Своє фото",
                "Предмет героя", "Меч воїна", "Стара книга", "Рожевий персик", "Свіжа морква", "Слід лапки"
            },
            PropNames = new[]
            {
                "Сушена рибка", "Льодяник-тростина", "Рожева сасумата", "Синя сасумата", "Посох Усагі",
                "Рожевий персик", "Меч воїна", "Пінний напій", "Миска рамену", "Стара книга",
                "Морква-ключ", "Тенісний м'яч", "Велика кістка", "Подушка-серце", "Смажена курка",
                "Жолудь", "Вінчик", "Насінина",
                "Розряд блискавки", "Вогняна куля", "Крижаний кристал", "Молот землетрусу", "Маска тіні", "Зоряна паличка",
                "Лісова ягода", "Пагін бамбука", "Перлова мушля", "Фрисбі", "Золотий юдзу", "Срібна сардина",
                "Тризуб хвиль", "Віяло сакури", "Сюрикен вітру", "Сонячний щит", "Звуковий мікрофон", "Кристал-призма"
            },
            PowerNames = new[] { "Авто", "Вимк.", "Блискавка", "Вогонь", "Лід", "Трус", "Тінь", "Зірки", "Вода", "Квіти", "Вітер", "Сонце", "Звук", "Кристал" },
            IdleToyNames = new[] { "Немає", "Сюрприз", "Клубок", "Мишка", "Перо", "Рибка" },
            ThemeNames = new[] { "Теплий бурштин", "Червона пряжа", "Золотий кіт" },
            ShadingNames = new[] { "М'яке 3D", "Пласке", "Оксамит" },
            OutlineNames = new[] { "Авто", "Наліпка", "Тонкий", "Немає" },
            CoatVariantNames = new[] { "Оригінал", "Візер. 1", "Візер. 2" },
            CoatVariantTags = new[] { "Лінкс", "Зірка", "Білосніж.", "Ван", "Шкарпетки", "Зірочка", "Зима", "Захід", "Місячний", "Золотий" },
            ReactionNames = new[] { "Ляпас кліком", "Перекид колесом", "Трус-памороки", "Клубок при тязі", "Клавіші звуку", "Оберт зайнятий", "Стрибок і дрифт", "Витівки простою", "Тихі кроки" },
            Sizes = new[] { "Крихітний", "Малий", "Середній", "Великий", "Велетенський" },
            StudioActions = new[]
            {
                "Вмивання", "Місити лапками", "Мисливський стрибок", "Голос",
                "Ліва лапка", "Права лапка", "Обидві лапки", "Перекид",
                "Весела дзиґа", "Запаморочення", "Дрімота", "Потягушки",
                "Почухати вухо", "Ловля метелика", "Гра з іграшкою", "Переляк-стрибок",
                "Сальто назад", "Турбо-дрифт", "Крастися тихо", "Гонитва за хвостом",
                "Помахати лапкою", "Гучний чих", "Велике позіхання", "Животиком догори",
                "Танець перемоги", "Визирнути з краю", "Лапки бонго", "Коронний прийом"
            },
            QuickChips = new[] { "Вмитися", "Іграшка", "3 ляпаси", "Кістки" }
        },
        // 18: Malay (ms)
        new Locale
        {
            FontFamily = "Segoe UI",
            TrayText = "MyCursorPet 3D · Klik: menu · Dwi-klik: studio",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "Pentas 3D",
            StageDragHint = "Heret · 2× reset",
            HotkeyHint = "←/→ haiwan · 1–6 tab · Ruang tepuk · B tulang",
            TabLook = "Haiwan",
            TabCursor = "Kursor",
            TabActions = "Aksi",
            TabSettings = "Tetapan",
            TabTools = "Alat",
            TabSupport = "Sokong",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (Antarabangsa)",
            DonateCopyAll = "Salin semua",
            DonateCopied = "Disalin",
            DonateClickHint = "Klik mana-mana baris untuk menyalin nilai tepat ke papan keratan.",
            DonateQrTitle = "VietQR (Vietnam)",
            DonateQrDesc = "Imbas dengan mana-mana aplikasi bank Vietnam untuk pindahan segera 24/7.",
            DonateCopyAcct = "Salin Akaun",
            DonateSaveQr = "Simpan QR…",
            DonateDirectNote = "Pindahan terus ke NGUYEN DUC QUI (VietinBank) · Tiada potongan platform.",
            ToolsCapSection = "Tangkap Skrin, Lukis Vektor, Pin & Kongsi",
            ToolsProdSection = "Produktiviti 1 Saat & Pembentangan",
            ToolsCompSection = "Teman Pintar & .petpack",
            ToolsHotkeyHint = "Alt + kekunci",
            ToolSnip = "Tangkap",
            ToolPin = "Pin",
            ToolHistory = "Sejarah",
            ToolGif = "Rakam GIF",
            ToolCaptureWithPet = "Sertakan haiwan dalam tangkapan",
            ToolDropShelf = "Bakul Fail",
            ToolOcr = "OCR",
            ToolColor = "Warna",
            ToolRuler = "Pembaris",
            ToolClip = "Klip",
            ToolLiveDraw = "Lukis Skrin",
            ToolSpotlight = "Lampu Sorot",
            ToolMagnifier = "Kanta Pembesar",
            ToolPresHud = "HUD Kekunci",
            ToolStickyNote = "Nota",
            ToolPomodoro = "Pomodoro",
            SquadSettingLabel = "Pasukan haiwan",
            ToolMusicDance = "Tarian muzik",
            ToolEyeRest = "Rehat mata 20m",
            ToolHydration = "Ingat minum",
            ToolContextAware = "Konteks IDE/Bat.",
            ToolExportPack = "Eksport .petpack…",
            ToolImportPack = "Import .petpack…",
            TrayQuickSnip = "Tangkap",
            TrayQuickPin = "Pin",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "Nota",
            CoatSection = "Pilih Watak 3D (42)",
            RandomCoat = "Rawak",
            SizeSection = "Saiz Haiwan",
            PowerSection = "Kuasa Hebat GPU",
            IdleToySection = "Mainan Semasa Melahu",
            ThemeSection = "Tema Rekaan Studio",
            ActionTabBasic = "Asas (16)",
            ActionTabAdvanced = "Lanjutan 3D (12)",
            ActionTabTriggers = "Pencetus (9)",
            BongoOnTypeLabel = "Turut menaip bersama anda",
            BlockedByTyping = "Dimatikan semasa turut menaip", BlockedByHiddenPet = "Haiwan disorok",
            LookPatternLabel = "Corak",
            LookFurLabel = "Bulu",
            LookMarkLabel = "Belang",
            LookEyeLabel = "Mata",
            LookResetBtn = "Asal",
            ReactionsResetBtn = "Hidupkan Semua",
            ShowcaseBtn = "Pameran",
            SafeClearanceLabel = "Elak titik klik",
            MarkerStyleLabel = "Penanda:",
            SettingsPageGeneral = "Umum",
            SettingsPageHotkeys = "Pintas",
            SettingsPageLanguages = "Bahasa",
            LangSearchPlaceholder = "Cari bahasa (Việt, 日本語, ms…)",
            LangSearchNoResult = "Tiada bahasa ditemui",
            LangSearchClear = "Padam",
            LangPickerHint = "Pilih daripada 20 bahasa…",
            HotkeyZoomLabel = "Zum kanta / saiz lampu sorot",
            ToggleHotkeyLabel = "Jeda / sambung",
            HotkeyRecordPrompt = "Tekan kekunci… (Esc)",
            HotkeyConflictMsg = "Kekunci pintas ini sedang digunakan. Pilih gabungan lain dengan Ctrl atau Alt.",
            DropPackOverlay = "Lepas fail .petpack untuk mengimport",
            CursorSection = "Barang Khas & Mainan Kursor",
            CursorSafeNote = "Tukar serta-merta · Pulih automatik bila keluar",
            CursorImport = "Import Kursor Tersuai (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "Import (.ani/.gif/.png)…",
            CursorAdvancedBtn = "Lanjutan (Hotspot / .ani / .gif)…",
            FullCursorPackLabel = "Pek Kursor Windows Penuh (Memuat / Pautan / Tatal)",
            SignatureAutoTitle = "Ikut barang khas haiwan secara automatik",
            SignatureAutoBadge = "Auto",
            LaserTrailLabel = "Jejak laser",
            ToyReactionLabel = "Tindak balas mainan",
            CursorDialogTitle = "Pilih Fail Kursor Tersuai (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "Penyunting Pek Kursor & Titik Klik (Hotspot)",
            CursorEditorPickBtn = "Pilih (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "Jana peranan lain secara automatik daripada Utama",
            CursorEditorClearRole = "Padam Peranan",
            CursorEditorResetAll = "Set Semula",
            CursorEditorHotspotAuto = "Auto",
            CursorEditorHotspotHint = "Klik atau heret pada grid zum 6× untuk menetapkan piksel klik yang tepat.",
            CursorEditorApply = "Guna",
            CursorEditorCancel = "Batal",
            CursorEditorAutoDesc = "Dijana secara automatik (tiada fail khusus)",
            CursorEditorErrSize = "Fail kursor melebihi had 4 MB.",
            CursorEditorErrDecode = "Gagal menyahkod fail kursor atau imej yang dipilih.",
            CursorRoleNames = new[] { "Biasa", "Latar", "Sibuk", "Pautan", "Teks", "Tatal" },
            CursorOnlyBtn = "Kursor Sahaja",
            CursorOnlyShowBtn = "Papar Haiwan",
            CursorOnlyToggle = "Sorok haiwan, kekalkan kursor mainan",
            CursorOnlyNote = "Haiwan disorok · kursor aktif",
            ThrowYarnBtn = "Baling Bola Benang",
            PutYarnBtn = "Simpan Bola Benang",
            ShowBonesChip = "Tulang 3D",
            MenuOpen = "Buka Studio",
            MenuCharacters = "Watak 3D",
            MenuFishCursor = "Kursor Ikan",
            MenuCursorOnly = "Sorok Haiwan (Kursor Sahaja)",
            MenuThrowYarn = "Baling Bola Benang",
            MenuPutYarn = "Simpan Bola Benang",
            MenuPause = "Jeda Semua",
            MenuQuit = "Keluar MyCursorPet 3D",
            MenuStateOn = "Hidup",
            MenuStateOff = "Mati",
            MenuCustomizeBtn = "Buka Studio",
            VolumeSection = "Kelantangan Bunyi",
            SoundToggleLabel = "Kesan Bunyi",
            OpacitySection = "Kelegapan Haiwan",
            YarnLabel = "Benang semasa mengheret",
            CaptureHideLabel = "Sorok ketika rakam",
            HideTypingLabel = "Malap semasa menaip",
            HideFullscreenLabel = "Sorok dalam skrin penuh",
            ShrinkMenuLabel = "Kecilkan dekat menu",
            AllowSleepLabel = "Tidur sejenak bila melahu",
            AvoidTextLabel = "Elak menutup teks",
            FindSpaceLabel = "Berdiri di ruang lapang",
            ReactSystemLabel = "Tindak balas sistem",
            StartLoginLabel = "Mula bersama Windows",
            LanguageSection = "Bahasa Antara Muka",
            Pause = "Jeda",
            Resume = "Sambung",
            Quit = "Keluar",
            Mute = "Senyap",
            Timeout = "Masa permulaan tamat",
            RunningNote = "3D VSync Langsung · GPU D3D11",
            PausedNote = "Dijeda",
            GroupNames = new[] { "Kucing (8)", "Chiikawa (8)", "Haiwan Peliharaan (8)", "Wira (12)", "Hidupan Liar (6)" },
            GroupShortNames = new[] { "Kucing", "Chiikawa", "Peliharaan", "Wira", "Liar" },
            Coats = new[]
            {
                "Kucing Hitam", "Kucing Belang Jingga", "Putih · Hati", "Kucing Kaliko", "Belang Perak", "Belang Kelabu", "Kucing Siam", "Kucing Krismas",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (Kilat)", "Emberfox (Api)", "Frostbun (Ais)", "Bouldor (Gegaran)", "Duskclaw (Bayang)", "Novahound (Bintang)",
                "Musang Merah", "Panda Merah", "Ketam Karang", "Golden Retriever", "Kapibara Zen", "Penguin Maharaja",
                "Tideguin (Air)", "Bloompan (Flora)", "Galewolf (Angin)", "Solalion (Suria)", "Pulsechip (Bunyi)", "Prismbara (Kristal)"
            },
            Cursors = new[]
            {
                "Lalai Sistem", "Titik Laser", "Ikan Kering", "Bola Benang", "Bulu Mainan", "Tikus Kain", "Titik Mini", "Imej Tersuai",
                "Khas Haiwan", "Pedang Pahlawan", "Buku Cerita", "Pic Merah Jambu", "Lobak Segar", "Tapak Kaki"
            },
            PropNames = new[]
            {
                "Ikan Kering", "Gula Tongkat", "Sasumata Merah Jambu", "Sasumata Biru", "Tongkat Usagi",
                "Pic Merah Jambu", "Pedang Pahlawan", "Minuman Buih", "Mangkuk Ramen", "Buku Cerita",
                "Lobak Kunci", "Bola Tenis", "Tulang Besar", "Bantal Hati", "Ayam Panggang",
                "Buah Oak", "Pemukul Telur", "Biji Bunga Matahari",
                "Panahan Kilat", "Bebola Api", "Kristal Ais", "Tukul Gegaran", "Topeng Bayang", "Tongkat Bintang",
                "Beri Hutan", "Rebung Buluh", "Kerang Mutiara", "Cakera Terbang", "Yuzu Emas", "Sardin Perak",
                "Trisula Air", "Kipas Sakura", "Shuriken Angin", "Perisai Suria", "Mikrofon Sonik", "Kristal Prisma"
            },
            PowerNames = new[] { "Auto", "Mati", "Kilat", "Api", "Ais", "Gegaran", "Bayang", "Bintang", "Air", "Flora", "Angin", "Suria", "Bunyi", "Kristal" },
            IdleToyNames = new[] { "Tiada", "Kejutan", "Benang", "Tikus", "Bulu", "Ikan" },
            ThemeNames = new[] { "Ambar Hangat", "Benang Merah", "Kucing Emas" },
            ShadingNames = new[] { "3D Lembut", "Rata", "Baldu" },
            OutlineNames = new[] { "Auto", "Pelekat", "Nipis", "Tiada" },
            CoatVariantNames = new[] { "Asal", "Varian 1", "Varian 2" },
            CoatVariantTags = new[] { "Lynx", "Bintang", "Salji", "Van Turki", "Stokin", "Bintang", "Musim sejuk", "Senja", "Bulan", "Emas" },
            ReactionNames = new[] { "Tepuk Klik", "Golek Tatal", "Goncang Pening", "Heret Benang", "Kekunci Bunyi", "Pusing Sibuk", "Terpa & Drift", "Gelagat Melahu", "Langkah Lembut" },
            Sizes = new[] { "Amat kecil", "Kecil", "Sederhana", "Besar", "Amat besar" },
            StudioActions = new[]
            {
                "Basuh Muka", "Menguli", "Lompat Terpa", "Memanggil",
                "Tepuk Kiri", "Tepuk Kanan", "Tepuk Dua Kaki", "Bergolek",
                "Pusing Gembira", "Jatuh Pening", "Tidur Sejenak", "Menggeliat",
                "Garu Telinga", "Kejar Rama-rama", "Main Mainan", "Lompat Terkejut",
                "Salto Belakang", "Drift Pantas", "Mengendap", "Kejar Ekor",
                "Lambai Tangan", "Bersin Kuat", "Menguap Besar", "Terlentang Perut",
                "Tarian Kemenangan", "Mengintai Tepi", "Tepuk Bongo", "Gaya Khas"
            },
            QuickChips = new[] { "Basuh", "Mainan", "3 Tepuk", "Tulang" }
        },
        // 19: Hindi (hi)
        new Locale
        {
            FontFamily = "Nirmala UI",
            TrayText = "MyCursorPet 3D · क्लिक: मेनू · डबल-क्लिक: स्टूडियो",
            StudioTitle = "MyCursorPet 3D",
            StageTitle = "लाइव 3D मंच",
            StageDragHint = "घुमाएँ · डबल-क्लिक रीसेट",
            HotkeyHint = "←/→ पालतू · 1–6 टैब · Space पंजा · B हड्डियाँ",
            TabLook = "पालतू",
            TabCursor = "कर्सर",
            TabActions = "क्रियाएँ",
            TabSettings = "सेटिंग्स",
            TabTools = "उपकरण",
            TabSupport = "सहयोग",
            DonatePageWise = "Wise / Remitly (VND)",
            DonatePageSwift = "SWIFT (अंतर्राष्ट्रीय)",
            DonateCopyAll = "सब कॉपी करें",
            DonateCopied = "कॉपी हुआ",
            DonateClickHint = "क्लिपबोर्ड पर सटीक मान कॉपी करने के लिए किसी भी पंक्ति पर क्लिक करें।",
            DonateQrTitle = "VietQR (वियतनाम)",
            DonateQrDesc = "24/7 तुरंत ट्रांसफ़र के लिए किसी भी वियतनाम बैंकिंग ऐप से स्कैन करें।",
            DonateCopyAcct = "खाता कॉपी",
            DonateSaveQr = "QR सहेजें…",
            DonateDirectNote = "NGUYEN DUC QUI (VietinBank) को सीधा बैंक ट्रांसफ़र · कोई प्लेटफ़ॉर्म शुल्क नहीं।",
            ToolsCapSection = "स्क्रीन कैप्चर, वेक्टर ड्राइंग, पिन और शेयर",
            ToolsProdSection = "1-सेकंड उत्पादकता और प्रस्तुति",
            ToolsCompSection = "स्मार्ट साथी और .petpack",
            ToolsHotkeyHint = "Alt + कुंजी",
            ToolSnip = "स्निप",
            ToolPin = "पिन",
            ToolHistory = "इतिहास",
            ToolGif = "GIF रिकॉर्ड",
            ToolCaptureWithPet = "स्निप में पालतू शामिल करें",
            ToolDropShelf = "फ़ाइल टोकरी",
            ToolOcr = "OCR",
            ToolColor = "रंग",
            ToolRuler = "रूलर",
            ToolClip = "क्लिप",
            ToolLiveDraw = "लाइव ड्रॉ",
            ToolSpotlight = "स्पॉटलाइट",
            ToolMagnifier = "आवर्धक",
            ToolPresHud = "कुंजी HUD",
            ToolStickyNote = "नोट",
            ToolPomodoro = "पोमोडोरो",
            SquadSettingLabel = "साथी पालतू दल",
            ToolMusicDance = "संगीत नृत्य",
            ToolEyeRest = "20मि आँख आराम",
            ToolHydration = "पानी अलर्ट",
            ToolContextAware = "IDE/बैटरी AI",
            ToolExportPack = ".petpack निर्यात…",
            ToolImportPack = ".petpack आयात…",
            TrayQuickSnip = "स्निप",
            TrayQuickPin = "पिन",
            TrayQuickOcr = "OCR",
            TrayQuickNote = "नोट",
            CoatSection = "3D पात्र चुनें (42)",
            RandomCoat = "रैंडम",
            SizeSection = "पालतू का आकार",
            PowerSection = "GPU सुपरहीरो शक्तियाँ",
            IdleToySection = "खाली समय का खिलौना",
            ThemeSection = "स्टूडियो थीम",
            ActionTabBasic = "क्लासिक (16)",
            ActionTabAdvanced = "उन्नत 3D (12)",
            ActionTabTriggers = "प्रतिक्रिया (9)",
            BongoOnTypeLabel = "आपके साथ टाइप करता है",
            BlockedByTyping = "साथ टाइप करते समय बंद", BlockedByHiddenPet = "पालतू छिपा है",
            LookPatternLabel = "पैटर्न",
            LookFurLabel = "फर",
            LookMarkLabel = "धारियाँ",
            LookEyeLabel = "आँखें",
            LookResetBtn = "रीसेट",
            ReactionsResetBtn = "सभी चालू करें",
            ShowcaseBtn = "प्रदर्शन",
            SafeClearanceLabel = "क्लिक बिंदु खाली रखें",
            MarkerStyleLabel = "चिह्न:",
            SettingsPageGeneral = "सामान्य",
            SettingsPageHotkeys = "शॉर्टकट",
            SettingsPageLanguages = "भाषा",
            LangSearchPlaceholder = "भाषा खोजें (Việt, 日本語, hi…)",
            LangSearchNoResult = "कोई भाषा नहीं मिली",
            LangSearchClear = "साफ़ करें",
            LangPickerHint = "20 भाषाओं में से चुनें…",
            HotkeyZoomLabel = "आवर्धक ज़ूम / स्पॉटलाइट आकार",
            ToggleHotkeyLabel = "रोकें / जारी रखें",
            HotkeyRecordPrompt = "कुंजी दबाएँ… (Esc)",
            HotkeyConflictMsg = "यह शॉर्टकट पहले से उपयोग में है। Ctrl या Alt के साथ दूसरा चुनें।",
            DropPackOverlay = "आयात करने के लिए .petpack छोड़ें",
            CursorSection = "खास वस्तुएँ और कर्सर खिलौने",
            CursorSafeNote = "तुरंत बदलें · बाहर निकलने पर स्वतः रीसेट",
            CursorImport = "कस्टम कर्सर आयात करें (.ani / .gif / .cur / .ico / .png)…",
            CursorImportShort = "आयात (.ani/.gif/.png)…",
            CursorAdvancedBtn = "उन्नत (हॉटस्पॉट / .ani / .gif)…",
            FullCursorPackLabel = "पूर्ण Windows कर्सर पैक (लोडिंग / लिंक / स्क्रॉल)",
            SignatureAutoTitle = "पालतू की खास वस्तु स्वतः चुनें",
            SignatureAutoBadge = "ऑटो",
            LaserTrailLabel = "लेज़र रेखा",
            ToyReactionLabel = "खिलौना प्रतिक्रिया",
            CursorDialogTitle = "कस्टम कर्सर चुनें (.ani / .gif / .cur / .ico / .png)",
            CursorEditorTitle = "कस्टम कर्सर सूट और हॉटस्पॉट संपादक",
            CursorEditorPickBtn = "चुनें (.ani/.gif/.cur/.ico/.png)…",
            CursorEditorAutoFill = "मुख्य कर्सर से अन्य भूमिकाएँ स्वतः बनाएँ",
            CursorEditorClearRole = "भूमिका हटाएँ",
            CursorEditorResetAll = "सब रीसेट करें",
            CursorEditorHotspotAuto = "ऑटो",
            CursorEditorHotspotHint = "सटीक क्लिक पिक्सेल सेट करने के लिए 6× ज़ूम ग्रिड पर क्लिक या ड्रैग करें।",
            CursorEditorApply = "लागू करें",
            CursorEditorCancel = "रद्द करें",
            CursorEditorAutoDesc = "स्वतः निर्मित (कोई अलग फ़ाइल नहीं चुनी गई)",
            CursorEditorErrSize = "कर्सर फ़ाइल 4 MB की सीमा से अधिक है।",
            CursorEditorErrDecode = "चयनित कर्सर या चित्र फ़ाइल को पढ़ा नहीं जा सका।",
            CursorRoleNames = new[] { "सामान्य", "पृष्ठभूमि", "व्यस्त", "लिंक", "टेक्स्ट", "स्क्रॉल" },
            CursorOnlyBtn = "केवल कर्सर",
            CursorOnlyShowBtn = "पालतू दिखाएँ",
            CursorOnlyToggle = "पालतू छिपाएँ, खिलौना कर्सर रखें",
            CursorOnlyNote = "पालतू छिपा · कर्सर सक्रिय",
            ThrowYarnBtn = "ऊन का गोला फेंकें",
            PutYarnBtn = "ऊन का गोला रखें",
            ShowBonesChip = "3D हड्डियाँ",
            MenuOpen = "स्टूडियो खोलें",
            MenuCharacters = "3D पात्र",
            MenuFishCursor = "मछली कर्सर",
            MenuCursorOnly = "पालतू छिपाएँ (केवल कर्सर)",
            MenuThrowYarn = "ऊन का गोला फेंकें",
            MenuPutYarn = "ऊन का गोला हटाएँ",
            MenuPause = "सब रोकें",
            MenuQuit = "MyCursorPet 3D बंद करें",
            MenuStateOn = "चालू",
            MenuStateOff = "बंद",
            MenuCustomizeBtn = "स्टूडियो खोलें",
            VolumeSection = "ध्वनि वॉल्यूम",
            SoundToggleLabel = "ध्वनि प्रभाव",
            OpacitySection = "पारदर्शिता",
            YarnLabel = "खींचते समय ऊन का गोला",
            CaptureHideLabel = "रिकॉर्डिंग में छिपाएँ",
            HideTypingLabel = "टाइप करते समय धुंधला",
            HideFullscreenLabel = "फ़ुलस्क्रीन में छिपाएँ",
            ShrinkMenuLabel = "मेनू के पास छोटा करें",
            AllowSleepLabel = "खाली समय में झपकी",
            AvoidTextLabel = "टेक्स्ट से दूर रहें",
            FindSpaceLabel = "खाली जगह पर खड़े हों",
            ReactSystemLabel = "सिस्टम प्रतिक्रियाएँ",
            StartLoginLabel = "Windows के साथ शुरू करें",
            LanguageSection = "इंटरफ़ेस भाषा",
            Pause = "रोकें",
            Resume = "जारी रखें",
            Quit = "बाहर निकलें",
            Mute = "म्यूट",
            Timeout = "स्टार्टअप समय समाप्त",
            RunningNote = "लाइव 3D VSync · D3D11 GPU",
            PausedNote = "रुका हुआ",
            GroupNames = new[] { "बिल्लियाँ (8)", "Chiikawa (8)", "पालतू दोस्त (8)", "सुपरहीरो (12)", "वन्यजीव (6)" },
            GroupShortNames = new[] { "बिल्लियाँ", "Chiikawa", "दोस्त", "हीरो", "वन्यजीव" },
            Coats = new[]
            {
                "काली बिल्ली", "नारंगी धारीदार", "सफ़ेद · दिल", "तिरंगी बिल्ली", "चाँदी धारीदार", "भूरी धारीदार", "सियामी बिल्ली", "क्रिसमस बिल्ली",
                "Chiikawa", "Hachiware", "Usagi", "Momonga", "Rakko", "Kurimanju", "Shisa", "Furuhonya",
                "Snowball", "Max", "Duke", "Gidget", "Chloe", "Mel", "Buddy", "Norman",
                "Voltpaw (बिजली)", "Emberfox (अग्नि)", "Frostbun (बर्फ़)", "Bouldor (भूकंप)", "Duskclaw (छाया)", "Novahound (तारे)",
                "लाल लोमड़ी", "लाल पांडा", "कोरल केकड़ा", "गोल्डन रिट्रीवर", "ज़ेन कैपीबारा", "एम्परर पेंगुइन",
                "Tideguin (जल)", "Bloompan (पुष्प)", "Galewolf (वायु)", "Solalion (सूर्य)", "Pulsechip (ध्वनि)", "Prismbara (स्फटिक)"
            },
            Cursors = new[]
            {
                "सिस्टम डिफ़ॉल्ट", "लेज़र बिंदु", "सूखी मछली", "ऊन का गोला", "पंख खिलौना", "कपड़े का चूहा", "मिनी बिंदु", "कस्टम चित्र",
                "पात्र की वस्तु", "योद्धा तलवार", "कहानी की किताब", "गुलाबी आड़ू", "ताज़ा गाजर", "पंजे का निशान"
            },
            PropNames = new[]
            {
                "सूखी मछली", "कैंडी केन", "गुलाबी सासुमाता", "नीली सासुमाता", "उसागी छड़ी",
                "गुलाबी आड़ू", "योद्धा तलवार", "झागदार पेय", "रामेन कटोरा", "कहानी की किताब",
                "चाबी गाजर", "टेनिस बॉल", "बड़ी हड्डी", "दिल तकिया", "भुना चिकन",
                "बलूत का फल", "फेंटनी", "सूरजमुखी बीज",
                "बिजली की कड़क", "अग्नि गोला", "हिम क्रिस्टल", "भूकंप हथौड़ा", "छाया मुखौटा", "सितारा छड़ी",
                "जंगली बेरी", "बाँस का अंकुर", "मोती सीप", "फ़्रिसबी", "सुनहरा युज़ू", "चाँदी मछली",
                "जल त्रिशूल", "पुष्प पंखा", "चक्रवात शुरिकेन", "सूर्य ढाल", "सोनिक माइक", "प्रिज़्म क्रिस्टल"
            },
            PowerNames = new[] { "ऑटो", "बंद", "बिजली", "अग्नि", "बर्फ़", "भूकंप", "छाया", "तारे", "जल", "पुष्प", "वायु", "सूर्य", "ध्वनि", "स्फटिक" },
            IdleToyNames = new[] { "कोई नहीं", "सरप्राइज़", "ऊन", "चूहा", "पंख", "मछली" },
            ThemeNames = new[] { "गर्म अंबर", "लाल ऊन", "सुनहरी बिल्ली" },
            ShadingNames = new[] { "सॉफ्ट 3D", "सपाट", "मखमल" },
            OutlineNames = new[] { "ऑटो", "स्टिकर", "पतला", "बंद" },
            CoatVariantNames = new[] { "मूल", "रूप 1", "रूप 2" },
            CoatVariantTags = new[] { "लिंक्स", "तारा", "हिम श्वेत", "वैन", "सफ़ेद मोज़े", "माथा तारा", "शीत हिम", "संध्या", "चाँदनी", "स्वर्ण" },
            ReactionNames = new[] { "क्लिक पंजा", "स्क्रॉल लुढ़क", "हिलाने चक्कर", "ऊन खींचना", "वॉल्यूम कुंजी", "व्यस्त चक्कर", "झपट्टा व ड्रिफ्ट", "खाली हरकतें", "धीमे कदम" },
            Sizes = new[] { "नन्हा", "छोटा", "मध्यम", "बड़ा", "विशाल" },
            StudioActions = new[]
            {
                "चेहरा धोना", "पंजे दबाना", "शिकारी छलांग", "पुकारना",
                "बायाँ पंजा", "दायाँ पंजा", "दोनों पंजे", "लुढ़कना",
                "खुशी की चकरी", "चक्कर गिरना", "झपकी लेना", "अंगड़ाई लेना",
                "कान खुजाना", "तितली पकड़ना", "खिलौना खेलना", "चौंककर उछलना",
                "पीछे कलाबाज़ी", "पावर ड्रिफ्ट", "चुपके घात", "पूँछ पकड़ना",
                "हाथ हिलाना", "ज़ोरदार छींक", "बड़ी जम्हाई", "पेट के बल पलटना",
                "जीत का नाच", "किनारे से झाँकना", "बोंगो पंजे", "खास चाल"
            },
            QuickChips = new[] { "धोना", "खेलना", "3 पंजे", "हड्डियाँ" }
        }
    };

    static string LocalizeExtendedCallWord(int langId, string raw)
    {
        if (string.IsNullOrEmpty(raw)) return raw;
        if (langId == 6) // Spanish
        {
            switch (raw)
            {
                case "MEOW!": return "¡MIAU!";
                case "WOOF!":
                case "BARK!": return "¡GUAU!";
                case "HO HO!": return "¡JO JO!";
                case "WAH~!": return "¡BUAA~!";
                case "NYA~!": return "¡MIAU~!";
                case "YAHA!!": return "¡¡YAJA!!";
                case "LOOK!": return "¡MIRA!";
                case "ONWARD!": return "¡ADELANTE!";
                case "HAAA~!": return "¡AAA~!";
                case "RAMEN!": return "¡RAMEN!";
                case "READ~": return "A LEER~";
                case "BOSS!": return "¡JEFE!";
                case "MAX~!": return "¡MAX~!";
                case "MEH.": return "BAH.";
                case "SQUIRREL!": return "¡ARDILLA!";
                case "AAAH~": return "AAAH~";
                case "LOST?!": return "¿PERDIDO?!";
                case "ZAP!": return "¡ZAS!";
                case "FWOOSH!": return "¡FUUU!";
                case "BRRR!": return "¡BRRR!";
                case "BOOM!": return "¡BUM!";
                case "POOF!": return "¡PUF!";
                case "TA-DA!": return "¡TARÁN!";
                case "YIP!": return "¡YIP!";
                case "YUFF!": return "¡ÑUF~!";
                case "SNIP!": return "¡CLAC!";
                case "ZEN~": return "ZEN~";
                case "NOOT!": return "¡NUT!";
                case "SPLASH!": return "¡PLAF!";
                case "BLOOM!": return "¡FLORECE!";
                case "WHOOSH!": return "¡FUUUSH!";
                case "ROAR!": return "¡ROAAR!";
                case "BEAT!": return "¡RITMO!";
                case "PRISM!": return "¡PRISMA!";
            }
        }
        else if (langId == 7) // French
        {
            switch (raw)
            {
                case "MEOW!": return "MIAOU !";
                case "WOOF!":
                case "BARK!": return "WOUF !";
                case "HO HO!": return "HO HO !";
                case "WAH~!": return "OUIN~ !";
                case "NYA~!": return "MIAOU~ !";
                case "YAHA!!": return "YAHA !!";
                case "LOOK!": return "REGARDE !";
                case "ONWARD!": return "EN AVANT !";
                case "HAAA~!": return "AAAH~ !";
                case "RAMEN!": return "RAMEN !";
                case "READ~": return "LECTURE~";
                case "BOSS!": return "CHEF !";
                case "MAX~!": return "MAX~ !";
                case "MEH.": return "BOF.";
                case "SQUIRREL!": return "ÉCUREUIL !";
                case "AAAH~": return "AAAH~";
                case "LOST?!": return "PERDU ?!";
                case "ZAP!": return "ZZAP !";
                case "FWOOSH!": return "FWOUCH !";
                case "BRRR!": return "BRRR !";
                case "BOOM!": return "BOUM !";
                case "POOF!": return "POUF !";
                case "TA-DA!": return "TADA !";
                case "YIP!": return "YAP !";
                case "YUFF!": return "OUF~ !";
                case "SNIP!": return "CLAC !";
                case "ZEN~": return "ZEN~";
                case "NOOT!": return "NOUT !";
                case "SPLASH!": return "PLOUF !";
                case "BLOOM!": return "ÉCLOS !";
                case "WHOOSH!": return "VROUM !";
                case "ROAR!": return "ROAAR !";
                case "BEAT!": return "RYTHME !";
                case "PRISM!": return "PRISME !";
            }
        }
        else if (langId == 8) // German
        {
            switch (raw)
            {
                case "MEOW!": return "MIAU!";
                case "WOOF!":
                case "BARK!": return "WUFF!";
                case "HO HO!": return "HO HO!";
                case "WAH~!": return "WAAH~!";
                case "NYA~!": return "MIAU~!";
                case "YAHA!!": return "JAHA!!";
                case "LOOK!": return "SCHAU!";
                case "ONWARD!": return "VORWÄRTS!";
                case "HAAA~!": return "AAAH~!";
                case "RAMEN!": return "RAMEN!";
                case "READ~": return "LESEN~";
                case "BOSS!": return "BOSS!";
                case "MAX~!": return "MAX~!";
                case "MEH.": return "NAJA.";
                case "SQUIRREL!": return "HÖRNCHEN!";
                case "AAAH~": return "AAAH~";
                case "LOST?!": return "VERLAUFEN?!";
                case "ZAP!": return "ZAPP!";
                case "FWOOSH!": return "WUSCH!";
                case "BRRR!": return "BRRR!";
                case "BOOM!": return "BUMM!";
                case "POOF!": return "PUFF!";
                case "TA-DA!": return "TADA!";
                case "YIP!": return "JAPP!";
                case "YUFF!": return "UFF~!";
                case "SNIP!": return "SCHNAPP!";
                case "ZEN~": return "ZEN~";
                case "NOOT!": return "NUT!";
                case "SPLASH!": return "PLATSCH!";
                case "BLOOM!": return "BLÜH!";
                case "WHOOSH!": return "ZISCH!";
                case "ROAR!": return "BRÜLL!";
                case "BEAT!": return "BEAT!";
                case "PRISM!": return "PRISMA!";
            }
        }
        else if (langId == 9) // Portuguese (Brazil)
        {
            switch (raw)
            {
                case "MEOW!": return "MIAU!";
                case "WOOF!":
                case "BARK!": return "AU AU!";
                case "HO HO!": return "HÔ HÔ!";
                case "WAH~!": return "BUÁ~!";
                case "NYA~!": return "MIAU~!";
                case "YAHA!!": return "IAHA!!";
                case "LOOK!": return "OLHA!";
                case "ONWARD!": return "AVANTE!";
                case "HAAA~!": return "AAAH~!";
                case "RAMEN!": return "LÁMEN!";
                case "READ~": return "LENDO~";
                case "BOSS!": return "CHEFE!";
                case "MAX~!": return "MAX~!";
                case "MEH.": return "TANTO FAZ.";
                case "SQUIRREL!": return "ESQUILO!";
                case "AAAH~": return "AAAH~";
                case "LOST?!": return "PERDIDO?!";
                case "ZAP!": return "ZAPT!";
                case "FWOOSH!": return "VUUSH!";
                case "BRRR!": return "BRRR!";
                case "BOOM!": return "BUM!";
                case "POOF!": return "PUF!";
                case "TA-DA!": return "TCHÃ-NÃ!";
                case "YIP!": return "YIP!";
                case "YUFF!": return "NHUF~!";
                case "SNIP!": return "CRAC!";
                case "ZEN~": return "ZEN~";
                case "NOOT!": return "NUT!";
                case "SPLASH!": return "TIBUM!";
                case "BLOOM!": return "FLORESCE!";
                case "WHOOSH!": return "VUUUSH!";
                case "ROAR!": return "RUGIDO!";
                case "BEAT!": return "BATIDA!";
                case "PRISM!": return "PRISMA!";
            }
        }
        else if (langId == 10) // Russian
        {
            switch (raw)
            {
                case "MEOW!": return "МЯУ!";
                case "WOOF!":
                case "BARK!": return "ГАВ!";
                case "HO HO!": return "ХО-ХО!";
                case "WAH~!": return "УАА~!";
                case "NYA~!": return "НЯ~!";
                case "YAHA!!": return "ЯХА!!";
                case "LOOK!": return "СМОТРИ!";
                case "ONWARD!": return "ВПЕРЁД!";
                case "HAAA~!": return "ХААА~!";
                case "RAMEN!": return "РАМЕН!";
                case "READ~": return "ЧИТАЮ~";
                case "BOSS!": return "БОСС!";
                case "MAX~!": return "МАКС~!";
                case "MEH.": return "НУ И ЛАДНО.";
                case "SQUIRREL!": return "БЕЛКА!";
                case "AAAH~": return "ААА~";
                case "LOST?!": return "ПОТЕРЯЛСЯ?!";
                case "ZAP!": return "БАЦ!";
                case "FWOOSH!": return "ВЖУХ!";
                case "BRRR!": return "БРРР!";
                case "BOOM!": return "БУМ!";
                case "POOF!": return "ПУФ!";
                case "TA-DA!": return "ТА-ДАМ!";
                case "YIP!": return "ТЯФ!";
                case "YUFF!": return "ФЫР~!";
                case "SNIP!": return "ЩЁЛК!";
                case "ZEN~": return "ДЗЕН~";
                case "NOOT!": return "НУТ!";
                case "SPLASH!": return "ПЛЮХ!";
                case "BLOOM!": return "ЦВЕТИ!";
                case "WHOOSH!": return "ФЬЮТЬ!";
                case "ROAR!": return "Р-Р-РАР!";
                case "BEAT!": return "РИТМ!";
                case "PRISM!": return "ПРИЗМА!";
            }
        }
        else if (langId == 11) // Indonesian
        {
            switch (raw)
            {
                case "MEOW!": return "MEONG!";
                case "WOOF!":
                case "BARK!": return "GUK!";
                case "HO HO!": return "HO HO!";
                case "WAH~!": return "HUAA~!";
                case "NYA~!": return "MEONG~!";
                case "YAHA!!": return "YAHA!!";
                case "LOOK!": return "LIHAT!";
                case "ONWARD!": return "MAJU!";
                case "HAAA~!": return "HAAA~!";
                case "RAMEN!": return "RAMEN!";
                case "READ~": return "BACA~";
                case "BOSS!": return "BOS!";
                case "MAX~!": return "MAX~!";
                case "MEH.": return "BIARIN.";
                case "SQUIRREL!": return "TUPAI!";
                case "AAAH~": return "AAAH~";
                case "LOST?!": return "NYASAR?!";
                case "ZAP!": return "JZAP!";
                case "FWOOSH!": return "WUSS!";
                case "BRRR!": return "BRRR!";
                case "BOOM!": return "DUAR!";
                case "POOF!": return "PUF!";
                case "TA-DA!": return "TADA!";
                case "YIP!": return "YIP!";
                case "YUFF!": return "NYUF~!";
                case "SNIP!": return "CEKREK!";
                case "ZEN~": return "SANTAI~";
                case "NOOT!": return "NUT!";
                case "SPLASH!": return "BYUR!";
                case "BLOOM!": return "MEKAR!";
                case "WHOOSH!": return "WUUUSH!";
                case "ROAR!": return "AUMMM!";
                case "BEAT!": return "IRAMA!";
                case "PRISM!": return "PRISMA!";
            }
        }
        else if (langId == 12) // Thai
        {
            switch (raw)
            {
                case "MEOW!": return "เหมียว!";
                case "WOOF!":
                case "BARK!": return "โฮ่ง!";
                case "HO HO!": return "โฮ่ โฮ่!";
                case "WAH~!": return "แง~!";
                case "NYA~!": return "เหมียว~!";
                case "YAHA!!": return "ยาฮ่า!!";
                case "LOOK!": return "ดูสิ!";
                case "ONWARD!": return "ลุยเลย!";
                case "HAAA~!": return "ฮ่าา~!";
                case "RAMEN!": return "ราเมง!";
                case "READ~": return "อ่านหนังสือ~";
                case "BOSS!": return "ลูกพี่!";
                case "MAX~!": return "แม็กซ์~!";
                case "MEH.": return "เฉยๆ";
                case "SQUIRREL!": return "กระรอก!";
                case "AAAH~": return "อ๊าา~";
                case "LOST?!": return "หลงทาง?!";
                case "ZAP!": return "เปรี๊ยะ!";
                case "FWOOSH!": return "พรึ่บ!";
                case "BRRR!": return "บรื๋อ!";
                case "BOOM!": return "ตูม!";
                case "POOF!": return "ปุ๊ง!";
                case "TA-DA!": return "แท่นแท้น!";
                case "YIP!": return "กิ๊ว!";
                case "YUFF!": return "ฟุด~!";
                case "SNIP!": return "ฉับ!";
                case "ZEN~": return "ชิล~";
                case "NOOT!": return "นู้ต!";
                case "SPLASH!": return "ซ่า!";
                case "BLOOM!": return "ผลิบาน!";
                case "WHOOSH!": return "ฟิ้วว!";
                case "ROAR!": return "โฮก!";
                case "BEAT!": return "จังหวะ!";
                case "PRISM!": return "วิบวับ!";
            }
        }
        else if (langId == 13) // Italian
        {
            switch (raw)
            {
                case "MEOW!": return "MIAO!";
                case "WOOF!":
                case "BARK!": return "BAU!";
                case "HO HO!": return "OH OH!";
                case "WAH~!": return "UAA~!";
                case "NYA~!": return "MIAO~!";
                case "YAHA!!": return "IAHA!!";
                case "LOOK!": return "GUARDA!";
                case "ONWARD!": return "AVANTI!";
                case "HAAA~!": return "AAAH~!";
                case "RAMEN!": return "RAMEN!";
                case "READ~": return "LEGGO~";
                case "BOSS!": return "CAPO!";
                case "MAX~!": return "MAX~!";
                case "MEH.": return "MAH.";
                case "SQUIRREL!": return "SCOIATTOLO!";
                case "AAAH~": return "AAAH~";
                case "LOST?!": return "PERSO?!";
                case "ZAP!": return "ZAP!";
                case "FWOOSH!": return "FUUSH!";
                case "BRRR!": return "BRRR!";
                case "BOOM!": return "BUM!";
                case "POOF!": return "PUF!";
                case "TA-DA!": return "TADÀ!";
                case "YIP!": return "YIP!";
                case "YUFF!": return "UFF~!";
                case "SNIP!": return "ZAC!";
                case "ZEN~": return "ZEN~";
                case "NOOT!": return "NUT!";
                case "SPLASH!": return "SPLASH!";
                case "BLOOM!": return "FIORISCI!";
                case "WHOOSH!": return "VUUSH!";
                case "ROAR!": return "ROAAR!";
                case "BEAT!": return "RITMO!";
                case "PRISM!": return "PRISMA!";
            }
        }
        else if (langId == 14) // Turkish
        {
            switch (raw)
            {
                case "MEOW!": return "MİYAV!";
                case "WOOF!":
                case "BARK!": return "HAV!";
                case "HO HO!": return "HO HO!";
                case "WAH~!": return "VAAY~!";
                case "NYA~!": return "MİYAV~!";
                case "YAHA!!": return "YAHA!!";
                case "LOOK!": return "BAK!";
                case "ONWARD!": return "İLERİ!";
                case "HAAA~!": return "HAAA~!";
                case "RAMEN!": return "RAMEN!";
                case "READ~": return "OKUMA~";
                case "BOSS!": return "PATRON!";
                case "MAX~!": return "MAX~!";
                case "MEH.": return "BOŞ VER.";
                case "SQUIRREL!": return "SİNCAP!";
                case "AAAH~": return "AAAH~";
                case "LOST?!": return "KAYIP?!";
                case "ZAP!": return "CIZZ!";
                case "FWOOSH!": return "FUUŞ!";
                case "BRRR!": return "BRRR!";
                case "BOOM!": return "GÜM!";
                case "POOF!": return "PUF!";
                case "TA-DA!": return "TADA!";
                case "YIP!": return "YİP!";
                case "YUFF!": return "PUF~!";
                case "SNIP!": return "ŞAK!";
                case "ZEN~": return "ZEN~";
                case "NOOT!": return "NUT!";
                case "SPLASH!": return "ŞAP!";
                case "BLOOM!": return "AÇIL!";
                case "WHOOSH!": return "VUUUŞ!";
                case "ROAR!": return "KÜKRE!";
                case "BEAT!": return "RİTİM!";
                case "PRISM!": return "PRİZMA!";
            }
        }
        else if (langId == 15) // Polish
        {
            switch (raw)
            {
                case "MEOW!": return "MIAU!";
                case "WOOF!":
                case "BARK!": return "HAU!";
                case "HO HO!": return "HO HO!";
                case "WAH~!": return "ŁAA~!";
                case "NYA~!": return "MIAU~!";
                case "YAHA!!": return "JAHA!!";
                case "LOOK!": return "PATRZ!";
                case "ONWARD!": return "NAPRZÓD!";
                case "HAAA~!": return "AAAH~!";
                case "RAMEN!": return "RAMEN!";
                case "READ~": return "CZYTAM~";
                case "BOSS!": return "SZEF!";
                case "MAX~!": return "MAX~!";
                case "MEH.": return "EHH.";
                case "SQUIRREL!": return "WIEWIÓRKA!";
                case "AAAH~": return "AAAH~";
                case "LOST?!": return "ZGUBIONY?!";
                case "ZAP!": return "BZZT!";
                case "FWOOSH!": return "BUCH!";
                case "BRRR!": return "BRRR!";
                case "BOOM!": return "BUM!";
                case "POOF!": return "PUF!";
                case "TA-DA!": return "TADAM!";
                case "YIP!": return "JAP!";
                case "YUFF!": return "PUF~!";
                case "SNIP!": return "CIACH!";
                case "ZEN~": return "ZEN~";
                case "NOOT!": return "NUT!";
                case "SPLASH!": return "PLUSK!";
                case "BLOOM!": return "ROZKWIT!";
                case "WHOOSH!": return "ŚWIST!";
                case "ROAR!": return "WRRR!";
                case "BEAT!": return "RYTM!";
                case "PRISM!": return "PRYZMAT!";
            }
        }
        else if (langId == 16) // Dutch
        {
            switch (raw)
            {
                case "MEOW!": return "MIAUW!";
                case "WOOF!":
                case "BARK!": return "WOEF!";
                case "HO HO!": return "HO HO!";
                case "WAH~!": return "WAAH~!";
                case "NYA~!": return "MIAUW~!";
                case "YAHA!!": return "JAHA!!";
                case "LOOK!": return "KIJK!";
                case "ONWARD!": return "VOORUIT!";
                case "HAAA~!": return "AAAH~!";
                case "RAMEN!": return "RAMEN!";
                case "READ~": return "LEZEN~";
                case "BOSS!": return "BAAS!";
                case "MAX~!": return "MAX~!";
                case "MEH.": return "BOEIE.";
                case "SQUIRREL!": return "EEKHOORN!";
                case "AAAH~": return "AAAH~";
                case "LOST?!": return "VERDWAALD?!";
                case "ZAP!": return "ZAP!";
                case "FWOOSH!": return "WOESJ!";
                case "BRRR!": return "BRRR!";
                case "BOOM!": return "BOEM!";
                case "POOF!": return "POEF!";
                case "TA-DA!": return "TADA!";
                case "YIP!": return "JEP!";
                case "YUFF!": return "OEF~!";
                case "SNIP!": return "KNIP!";
                case "ZEN~": return "ZEN~";
                case "NOOT!": return "NOET!";
                case "SPLASH!": return "PLONS!";
                case "BLOOM!": return "BLOEI!";
                case "WHOOSH!": return "ZOEFF!";
                case "ROAR!": return "BRUL!";
                case "BEAT!": return "RITME!";
                case "PRISM!": return "PRISMA!";
            }
        }
        else if (langId == 17) // Ukrainian
        {
            switch (raw)
            {
                case "MEOW!": return "НЯВ!";
                case "WOOF!":
                case "BARK!": return "ГАВ!";
                case "HO HO!": return "ХО-ХО!";
                case "WAH~!": return "УАА~!";
                case "NYA~!": return "НЯВ~!";
                case "YAHA!!": return "ЯХА!!";
                case "LOOK!": return "ДИВИСЬ!";
                case "ONWARD!": return "ВПЕРЕД!";
                case "HAAA~!": return "ХААА~!";
                case "RAMEN!": return "РАМЕН!";
                case "READ~": return "ЧИТАЮ~";
                case "BOSS!": return "БОС!";
                case "MAX~!": return "МАКС~!";
                case "MEH.": return "БАЙДУЖЕ.";
                case "SQUIRREL!": return "БІЛКА!";
                case "AAAH~": return "ААА~";
                case "LOST?!": return "ЗАГУБИВСЯ?!";
                case "ZAP!": return "БАЦ!";
                case "FWOOSH!": return "ФУУХ!";
                case "BRRR!": return "БРРР!";
                case "BOOM!": return "БУМ!";
                case "POOF!": return "ПУФ!";
                case "TA-DA!": return "ТА-ДАМ!";
                case "YIP!": return "ТЯВ!";
                case "YUFF!": return "ХИР~!";
                case "SNIP!": return "КЛАЦ!";
                case "ZEN~": return "ДЗЕН~";
                case "NOOT!": return "НУТ!";
                case "SPLASH!": return "ПЛЮСЬ!";
                case "BLOOM!": return "ЦВІТИ!";
                case "WHOOSH!": return "ВЖУХ!";
                case "ROAR!": return "Р-Р-РАР!";
                case "BEAT!": return "РИТМ!";
                case "PRISM!": return "ПРИЗМА!";
            }
        }
        else if (langId == 18) // Malay
        {
            switch (raw)
            {
                case "MEOW!": return "MIAU!";
                case "WOOF!":
                case "BARK!": return "GUK!";
                case "HO HO!": return "HO HO!";
                case "WAH~!": return "WAAH~!";
                case "NYA~!": return "MIAU~!";
                case "YAHA!!": return "YAHA!!";
                case "LOOK!": return "LIHAT!";
                case "ONWARD!": return "MARA!";
                case "HAAA~!": return "HAAA~!";
                case "RAMEN!": return "RAMEN!";
                case "READ~": return "BACA~";
                case "BOSS!": return "BOS!";
                case "MAX~!": return "MAX~!";
                case "MEH.": return "BIARLAH.";
                case "SQUIRREL!": return "TUPAI!";
                case "AAAH~": return "AAAH~";
                case "LOST?!": return "SESAT?!";
                case "ZAP!": return "ZAP!";
                case "FWOOSH!": return "WUSY!";
                case "BRRR!": return "BRRR!";
                case "BOOM!": return "DUM!";
                case "POOF!": return "PUF!";
                case "TA-DA!": return "TADA!";
                case "YIP!": return "YIP!";
                case "YUFF!": return "NYUF~!";
                case "SNIP!": return "KETIP!";
                case "ZEN~": return "TENANG~";
                case "NOOT!": return "NUT!";
                case "SPLASH!": return "CEBUR!";
                case "BLOOM!": return "MEKAR!";
                case "WHOOSH!": return "WUUUSY!";
                case "ROAR!": return "AUM!";
                case "BEAT!": return "RENTAK!";
                case "PRISM!": return "PRISMA!";
            }
        }
        else if (langId == 19) // Hindi
        {
            switch (raw)
            {
                case "MEOW!": return "म्याऊँ!";
                case "WOOF!":
                case "BARK!": return "भौं!";
                case "HO HO!": return "हो हो!";
                case "WAH~!": return "वाह~!";
                case "NYA~!": return "म्याऊँ~!";
                case "YAHA!!": return "याहा!!";
                case "LOOK!": return "देखो!";
                case "ONWARD!": return "आगे बढ़ो!";
                case "HAAA~!": return "हाआ~!";
                case "RAMEN!": return "रामेन!";
                case "READ~": return "पढ़ना~";
                case "BOSS!": return "बॉस!";
                case "MAX~!": return "मैक्स~!";
                case "MEH.": return "छोड़ो।";
                case "SQUIRREL!": return "गिलहरी!";
                case "AAAH~": return "आह~";
                case "LOST?!": return "खो गया?!";
                case "ZAP!": return "तड़!";
                case "FWOOSH!": return "फूश!";
                case "BRRR!": return "बुर्र!";
                case "BOOM!": return "धड़ाम!";
                case "POOF!": return "फुर्र!";
                case "TA-DA!": return "ता-दा!";
                case "YIP!": return "यिप!";
                case "YUFF!": return "फुफ~!";
                case "SNIP!": return "खट!";
                case "ZEN~": return "शांत~";
                case "NOOT!": return "नूट!";
                case "SPLASH!": return "छपाक!";
                case "BLOOM!": return "खिलो!";
                case "WHOOSH!": return "सन्न!";
                case "ROAR!": return "दहाड़!";
                case "BEAT!": return "ताल!";
                case "PRISM!": return "चमक!";
            }
        }
        return raw;
    }
}
