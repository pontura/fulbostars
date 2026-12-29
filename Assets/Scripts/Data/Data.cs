using UnityEngine;
using UnityEngine.SceneManagement;
using Fulbo.Game;
using Fulbo.UI;
using Fulbo.Onboarding;
using Fulbo.Energy;
using Fulbo.UI.Pvp;
using Fulbo.Tournamets;
using Fulbo.Stadiums;
using Fulbo.AssetsBundle;
using Fulbo.Fixture;
using System.Collections.Generic;

// #if UNITY_WEBGL
// using System.Runtime.InteropServices;
// #endif

namespace Fulbo
{
    public class Data : MonoBehaviour
    {

// #if UNITY_WEBGL
//        // public bool isMobileWEBGL;
//         [DllImport("__Internal")]
//         private static extern int IsMobileDevice();
// #endif

        public bool hasTorneo = true;
        static Data mInstance = null;
        string storeURL = "https://play.google.com/store/apps/details?id=com.yaguar.fulbostars";
        string purchaseHard = "com.yaguar.fulbostars.fulbo";

        string rankings_url = "https://ranking.fulbogalaxy.com/";
        string url_referrer = "https://fulbogalaxy.com/referrer.html";

        // Asset bundles en Firebase Hosting (db/../web/public/AssetBundles/<plataforma>/)
        string url_PROD = "https://fulbo-stars.web.app/";
        string url_DEV = "https://fulbo-stars.web.app/";

        string assetsBundlefolder = "AssetBundles";

        public string GetAssetsBundleFolder() {   return assetsBundlefolder;  }
        public string GetPurchaseURL() {   return purchaseHard;   }

        /// Texto de una tabla: content manager (cacheado en el celular) → bundle "sheets" → copia del build.
        public string GetSheetText(TextAsset file)
        {
            string name = file.name + ".txt";
            string t = ContentCache.Get(name);
            if (!string.IsNullOrEmpty(t)) return t;
            AssetsBundleLoader abl = AssetsBundleManager.Instance != null ? AssetsBundleManager.Instance.assetsBundleLoader : null;
            if (abl != null && abl.HasSheets()) t = abl.GetSheetText(name);
            if (!string.IsNullOrEmpty(t)) return t;
            Debug.LogWarning("[Content] " + name + ": uso la copia incluida en el build");
            return file.text;
        }
        public string GetStoreURL() {   return storeURL;   }

        public string GetURL()
        {
//#if UNITY_WEBGL
//            return ""; // RUTA RELATIVA:
//#else
            if (DB.DBManager.Instance.versionMode == DB.DBManager.versionModes.DEV)
                return url_DEV;
            return url_PROD;
            //#endif
        }
        public string GetURLForReferrerLink() { return url_referrer; }
        public string GetURLRankings()  {return rankings_url; }

        public string newScene;

        public bool isMobile { get { return _isMobile; } }
        
        bool _isMobile;

        /// Lo setea 0_Register (login del modo historia) antes de cargar 0_Init.
        public static modes? startMode;

        /// Flujo "solo torneo" de WebGL en celular. No aplica al build nativo de Android/iOS (que usa el modo historia).
        bool IsWebGLMobileFlow()
        {
#if UNITY_WEBGL
            return isMobile;
#else
            return false;
#endif
        }

        public UICanvas ui;

        [HideInInspector] public TournamentsData tournamentsData;
        [HideInInspector] public Purchasing.BuyingConsumables buyingConsumables;
        [HideInInspector] public ContentCache contentCache;
        [HideInInspector] public MatchData matchData;
        [HideInInspector] public Settings settings;
        [HideInInspector] public CharactersPositions charactersPositions;
        [HideInInspector] public UI.Texts texts;
        [HideInInspector] public TextsData textsData;
        [HideInInspector] public LevelBonusData levelBonusData;
        [HideInInspector] public SheetLoader sheetLoader;
        [HideInInspector] public MyTeam myTeam;
        [HideInInspector] public MyFigus myFigus;
        [HideInInspector] public ClubsData clubsData;
        [HideInInspector] public LangsManager langsManager;
        [HideInInspector] public PartyModeData partyModeData;
        [HideInInspector] public MarketplaceData marketplaceData;
        [HideInInspector] public PopupManager popupManager; 
        [HideInInspector] public EnergySystem energySystem; 
        [HideInInspector] public PvpData pvpData; 
        [HideInInspector] public PoolObjects pool; 
        [HideInInspector] public PricesData pricesData;
        [HideInInspector] public WebGLGamepadFix webGLGamepadFix;
        [HideInInspector] public FixtureManager fixtureManager;
#if UNITY_ANDROID
        [HideInInspector] public ReviewRequest reviewRequest;   
#endif
        public Fulbo.Input.FulboInputs fulboInputs;

        DataLoaderManager dataLoaderManager;

        public loadTypes loadType;
        public enum loadTypes
        {
            SERVER,
            DATABASE,
            LOCAL
        }

        public modes mode;
        public enum modes
        {
            STORYMODE,
            PARTYMODE,
            PVP
        }
        public int shortcut_upgrade_playerID;

        [SerializeField] public OnBoardingManager onBoardingManager;

        public static Data Instance
        {
            get
            {
                return mInstance;
            }
        }
        public void LoadLevel(string aLevelName)
        {
            Debug.Log("DATA LoadLevel " + aLevelName);
            this.newScene = aLevelName;
            switch(aLevelName)
            {
                case "GameOver": OnFadeDone(); return;
            }
            Events.OnFade(true, OnFadeDone);
        }
        void OnFadeDone()
        {
            SceneManager.LoadScene(newScene);
            Events.OnSceneLoaded(newScene);
        }
        void DestroySelf()
        {
            if (Application.isPlaying)
                Destroy(this.gameObject);
            else
                DestroyImmediate(this.gameObject);
        }
        void Awake()
        {
            if (this.GetType() != typeof(Data))
                DestroySelf();

            if (mInstance == null)
                mInstance = this as Data;
            else if (mInstance != this)
            {
                DestroySelf();
                return;
            }
            fulboInputs = new Fulbo.Input.FulboInputs();
            DontDestroyOnLoad(this);
            // PlayerPrefs.DeleteAll();
#if UNITY_WEBGL
        // if (!isMobile)
        // Cursor.visible = false; 
        // isMobile = true;
        //  if (!settings.mainSettings.isArcade && !isMobile)
        //  Screen.fullScreen = true;
        loadType = loadTypes.SERVER;
#elif UNITY_EDITOR

#elif UNITY_STANDALONE
            Cursor.visible = false; 
        loadType = loadTypes.LOCAL;
       // Screen.fullScreen = true;
#elif UNITY_ANDROID || UNITY_IOS
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        loadType = loadTypes.SERVER;
#endif
#if UNITY_ANDROID || UNITY_IOS
            // Build de celular (también en el Editor con target Android/iOS): controles táctiles y UI mobile.
            _isMobile = true;
#endif
            // Modo historia: 0_Register lo pide antes de cargar 0_Init (la escena tiene PARTYMODE serializado).
            if (startMode.HasValue)
                mode = startMode.Value;
            webGLGamepadFix = GetComponent<WebGLGamepadFix>();
            tournamentsData = GetComponent<TournamentsData>();
            buyingConsumables = GetComponent<Purchasing.BuyingConsumables>();
            if (buyingConsumables == null) buyingConsumables = gameObject.AddComponent<Purchasing.BuyingConsumables>();
            contentCache = GetComponent<ContentCache>();
            if (contentCache == null) contentCache = gameObject.AddComponent<ContentCache>();
            dataLoaderManager = GetComponent<DataLoaderManager>();
            langsManager = GetComponent<LangsManager>();
            matchData = GetComponent<MatchData>();
            sheetLoader = GetComponent<SheetLoader>();
            charactersPositions = GetComponent<CharactersPositions>();
            clubsData = GetComponent<ClubsData>();
            levelBonusData = GetComponent<LevelBonusData>();
            partyModeData = GetComponent<PartyModeData>();
            marketplaceData = GetComponent<MarketplaceData>();
            popupManager = GetComponentInChildren<PopupManager>();
            energySystem = new EnergySystem();
            pvpData = GetComponent<PvpData>();
            pool = GetComponent<PoolObjects>();
            pricesData = GetComponent<PricesData>();
            fixtureManager = GetComponent<FixtureManager>();
    #if UNITY_ANDROID
            reviewRequest = GetComponent<ReviewRequest>();
#endif

            if (DB.DBManager.Instance != null && DB.DBManager.Instance.DbUserData.type == DB.DBUserData.types.GUEST)
            {
                mode = modes.PARTYMODE;
                settings.mainSettings.isArcade = false; // not multiplayer:
            }
            ForceMode(mode);
        }
        void Start()
        {
// #if UNITY_WEBGL && !UNITY_EDITOR
//         _isMobile = IsMobileDevice() == 1;
// #endif
           // Debug.Log(" SystemInfo.deviceType isMobile: " + isMobile);
           // isMobile = SystemInfo.deviceType == DeviceType.Handheld;
            //isMobile = true; //hardcoded
           // print("SystemInfo.deviceType: " +SystemInfo.deviceType);
            langsManager.Init();
            dataLoaderManager = GetComponent<DataLoaderManager>();
            dataLoaderManager.Load(LoadReady);
        }
        // Torneo "La Grieta" jugado desde el modo historia (MainMenu -> Torneo). El partido corre con el
        // flujo del torneo de PC (PARTYMODE) y al terminar (Prensa) se vuelve al modo historia y al MainMenu.
        [HideInInspector] public bool storyTournament;
        MatchData.StateBackup storyMatchBackup;
        public void InitStoryTournament()
        {
            if (!storyTournament)
            {
                storyTournament = true;
                storyMatchBackup = matchData.Backup();
                CupsData.Instance.levels.EnterTournamentMode();
                DB.DBManager db = DB.DBManager.Instance;
                if (db.tournamentsManager == null)
                {
                    // Suma los goles al marcador global de la grieta (mismo backend que la versión de PC).
                    db.tournamentsManager = db.GetComponent<TournamentsManager>();
                    if (db.tournamentsManager == null)
                        db.tournamentsManager = db.gameObject.AddComponent<TournamentsManager>();
                }
                mode = modes.PARTYMODE;
            }
            tournamentsData.lastMatchGoles1 = 0;
            tournamentsData.lastMatchGoles2 = 0;
            InitTournament();
        }
        public void EndStoryTournament()
        {
            if (storyTournament)
            {
                storyTournament = false;
                tournamentsData.SetTournament(false);
                CupsData.Instance.levels.ExitTournamentMode();
                ForceMode(modes.STORYMODE);
                matchData.Reset();
                matchData.Restore(storyMatchBackup);
                storyMatchBackup = null;
            }
            LoadLevel("MainMenu");
        }
        public void InitTournament()
        {
            Data.Instance.tournamentsData.SetTournament(true);
            StadiumsData.Instance.SetRandomStadium();
            Data.Instance.matchData.SetTotalPlayers(8, 8);
            CupsData.Instance.levels.InitTournament();
            LoadLevel("TournamentSelector");
        }
        void LoadReady()
        {
           

            allLoaded = true;
            ui.Init();

            if (mode == modes.PARTYMODE)
            {
                if(Data.Instance.settings.mainSettings.isArcade)
                    Data.Instance.LoadLevel("Splash");
                else
                   InitAll();
            }
            else if (Fulbo.Game.GameManager.Instance != null)
                Fulbo.Game.GameManager.Instance.OnInit();
            else
            {
                // Precios/premios: PricesData.Start los saltea si el modo todavía era PARTYMODE (0_Init).
                pricesData.EnsureLoaded();
                Debug.Log("LoadReady");
                Debug.Log("state: " + DB.DBManager.Instance.DbUserData.state);
                //if(DB.DBManager.Instance.DbUserData.data.gameData.tutorialStep == 0)
                if (DB.DBManager.Instance.DbUserData.state == DB.DBUserData.userStates.FIRST_TIME)
                {
                    Debug.Log("referrerID");
                    string referrerID = DB.DBManager.Instance.GetComponent<InstallReferrer>().GetReferrer();
                    Debug.Log("referrerID " + referrerID);
                    int number;
                    if (referrerID != null && referrerID != "" && int.TryParse(referrerID, out number))
                    {
                        Events.OnPopup(Data.Instance.texts.Get("intro_referred"), OnFirstTimeReady);
                        Debug.Log("referrerID done" + referrerID);
                    }
                    else
                        OnFirstTimeReady();
                }
                else
                {
                    Events.OnLoading("AllDone");
                    Invoke("Delayed", 1);
                }
            }
        }
        void Delayed()
        {
            Data.Instance.LoadLevel("MainMenu");
        }
        void OnFirstTimeReady()
        {
            AudioManager.Instance.PlaySound("music", "music/music", true);
            AudioManager.Instance.FadeVolume("music", 0.3f);
            Data.Instance.onBoardingManager.BoardingNextScene();
        }
        bool allLoaded;
        public bool AllLoaded()
        {
            return allLoaded;
        }
        public void ForceMode(modes _mode)
        {
            this.mode = _mode;
            switch(mode)
            {
                case modes.PARTYMODE:
                    matchData.SetTotalPlayers(8, 8);
#if UNITY_STANDALONE
                    Data.Instance.loadType = Data.loadTypes.LOCAL;
                    if (settings.mainSettings.isArcade)
                        Data.Instance.settings.totalPlayersAvailable = 4;
#elif UNITY_ANDROID || UNITY_IOS
                    Data.Instance.loadType = Data.loadTypes.SERVER;
                    Data.Instance.settings.totalPlayersAvailable = 1;
#endif
                    onBoardingManager.gameObject.SetActive(false);
                    break;
                case modes.STORYMODE:
                    onBoardingManager.gameObject.SetActive(true);
                    // En 0_Init isTournament viene en true (flujo de PC): el modo historia no usa torneos.
                    if (tournamentsData != null) tournamentsData.SetTournament(false);
                    break;
            }
        }
        public void OnSummaryOver()
        {
            print("OnSummaryOver");
            if(IsWebGLMobileFlow())
            {
                InitTournament();
            }
            else if (storyTournament)
            {
                if (tournamentsData.IsTournament() && tournamentsData.lastMatchGoles1 != tournamentsData.lastMatchGoles2)
                    LoadLevel("Prensa");
                else
                    EndStoryTournament(); // empate o partido abandonado
            }
            else if( Data.Instance.fixtureManager.isFixtureHappening)
            {
                Data.Instance.fixtureManager.GameOver();
                Data.Instance.LoadLevel("Fixture");
            }
            else if(Data.Instance.settings.mainSettings.isArcade)
                Data.Instance.LoadLevel("Splash");
            else if(Data.Instance.tournamentsData.IsTournament() && Data.Instance.tournamentsData.lastMatchGoles1 != Data.Instance.tournamentsData.lastMatchGoles2)                    
                Data.Instance.LoadLevel("Prensa");
            else
            {
                Reset();
                Data.Instance.LoadLevel("SplashOptions");
            }
        }
        void Reset()
        {            
            if(!Data.Instance.fixtureManager.isFixtureHappening)
                Data.Instance.matchData.Reset();
            Data.Instance.tournamentsData.SetTournament(false);
        }
        public void Back()
        {   
            if (storyTournament)
            {
                EndStoryTournament();
                return;
            }
            Reset();
    
            if(IsWebGLMobileFlow())
                InitTournament();
            else if(Data.Instance.settings.mainSettings.isArcade)
                Data.Instance.LoadLevel("Splash");
            else
                Data.Instance.LoadLevel("SplashOptions");
        }
        public void InitAll()//cuando termina el intro
        {

#if UNITY_WEBGL
            Reset();
            InitTournament();
            return;
#endif
            Back();
            //InitTournament();
        }
        public void StartFixture(List<LevelData> selectedTeamsTags)
        {
            Data.Instance.fixtureManager.Init(selectedTeamsTags);
            Data.Instance.LoadLevel("Fixture");
        }
        public void PlayNextFixture()
        {
            StadiumsData.Instance.SetRandomStadium();
            Data.Instance.matchData.SetTotalPlayers(8, 8);
            
            int team1 = Data.Instance.fixtureManager.GetNextTeam(1);
            int team2 = Data.Instance.fixtureManager.GetNextTeam(2);

            CupsData.Instance.levels.InitData(team1,team2);

            if(!fixtureManager.GetNextTeamData(1).controlledInFixtures && !fixtureManager.GetNextTeamData(2).controlledInFixtures)
            {
                List<int> randomScores = new List<int>{0,1,2,3,4,5,6};
                Utils.Shuffle(randomScores);
                matchData.score = new Vector2(randomScores[0], randomScores[1]);
            }
            LoadLevel("PlayersTeamSelectorFixture");
        }
    }

}