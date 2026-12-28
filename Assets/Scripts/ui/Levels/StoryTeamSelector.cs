using Fulbo.DB;
using Fulbo.Game;
using Fulbo.Stadiums;
using Fulbo.UI.EditTeam;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static Fulbo.DB.DBUserData;
using Fulbo.Onboarding;
using System;

namespace Fulbo.UI
{
    // Versión modo historia (tienda) del selector de equipo, usada por la escena Levels.
    // MyTeamSelector queda para el modo party (TeamSelector).
    public class StoryTeamSelector : CascadeList
    {
       // [SerializeField] Text teamPowerComparisonField;

        [SerializeField] Text rewardText;
        public PositionsUIManager positionsUIManager;
        public PositionsUIManager positionsUIManager_team2;
        public int myTeamPositionID;
        public ClubShield[] clubShields;
        [SerializeField] GameObject replaceScreen;
        public Transform replaceContainer;
        public CharacterButton characterButton;
        List<CharacterButton> buttons;
        public int uniqueID;
        public bool isGoalKeeper;

        [SerializeField] Animation anim;

        [SerializeField] Image backgroundImage;
        [SerializeField] GameObject oponentScreen;
        [SerializeField] Transform stadiumContainer;


        [SerializeField] GameObject rewardAsset;

        public GameObject gotoMyTeamButton;
        public GameObject gotoVsButton;

        public Text[] teamNames;
        public states state;
        public enum states
        {
            CUPS,
            LEVELS,
            EDITING,
            PLAYING,
            REPLACING            
        }
        LevelData levelData;
        List<int> oponents;
        MyTeamTabs myTeamTabs;
        LevelsUI levelsUI;
        
        [SerializeField] TeamPowerUI teamPowerUI1;
        [SerializeField] TeamPowerUI teamPowerUI2;
        [SerializeField] Animation teamPowerAnim;

        public bool oponentsOn;

        [SerializeField] Button playBtn;

        public void Start()
        {
           // teamPowerComparisonField.text = Data.Instance.texts.Get("teamPowerComparison");
            stadiumContainer.gameObject.SetActive(false);
            Events.OnSkipOff();
            state = states.LEVELS;
            Data.Instance.ui.SetBackButton(true, Back);
            Events.OnTeamPowerRefresh += OnTeamPowerRefresh;
            //AudioManager.Instance.PlaySound("music", "music/music_tension", true);
            if (DB.DBManager.Instance.DbUserData.data.gameData.cups.activeCup > 0) {
                int levelID = DB.DBManager.Instance.DbUserData.data.gameData.cups.GetLevelActiveID();
                List<LevelData> levels = CupsData.Instance.GetAllLevelsFromCup(CupsData.Instance.force_open_cupID, CupsData.Instance.force_open_tier);
                if (levels != null && levels.Count > 1) {
                    if (levels[levels.Count - 2].id == levelID) {
                        Debug.Log("FINAL MATCH");
                        AudioManager.Instance.PlaySound("music", "music/music_tension", true);
                        AudioManager.Instance.ChangeVolume("music", 1f);
                    }
                }                
            }
        }
        void OnDestroy()
        {
            Events.OnTeamPowerRefresh -= OnTeamPowerRefresh;
            Data.Instance.charactersPositions.SaveNewPositions();
        }
        public void InitMyTeamSelector(bool isStartingCup=false)
        {
            stadiumContainer.gameObject.SetActive(true);
            myTeamTabs = GetComponent<MyTeamTabs>();

            gotoMyTeamButton.SetActive(false);
            gotoVsButton.SetActive(false);

           

            if (Data.Instance.mode == Data.modes.STORYMODE)
            {
                levelData = CupsData.Instance.GetActualLevel();
                rewardText.text = Utils.FormatNumbers(levelData.GetScoreWin(), false);
            }
            else
            {
                levelData = Data.Instance.pvpData.GetLevelData();
            }
            if (isStartingCup)
            {
                int cupID = levelData.cupID;
                Events.OnVoiceSay("cup" + cupID + "intro", null);
            }
            Data.Instance.matchData.AddRealTeam(levelData.oponents.Count);
            ResetScreens();
            clubShields[0].Init(Data.Instance.clubsData.GetData(1));

            if(DB.DBManager.Instance.DbUserData.data.gameData.hasVisitedMyTeam)
                Events.CheckTip(Game.Tutorial.TipsManager.Types.DRAG_CHARACTERS, null);

            Data.Instance.matchData.SetTotalPlayers( levelData.myTeamQty, levelData.oponents.Count);
            oponents = levelData.oponents;
            state = states.PLAYING;
            Levels_to_Vs();
            SetTeamNames();
            InitStadium();

            OnInit();

            Data.Instance.onBoardingManager.CheckHasReplayCups(levelData.cupID,levelData.tier);
        }
        void MyTeam()
        {
            Events.CheckTip(Game.Tutorial.TipsManager.Types.CHARACTERS_VIEW_STATS, null);
            anim.Play("myTeamTotal");
        }
        
        void Levels_to_Vs()
        {
            gotoMyTeamButton.SetActive(true);

            if (!Data.Instance.onBoardingManager.IsBoardingStepDone(OnBoardingManager.BoardingStepStates.SECOND_MATCH_PLAYED))
                gotoMyTeamButton.GetComponent<Button>().interactable = false;

            anim.Play("levels_to_vs");
            SetOponents();
            clubShields[1].Init(Data.Instance.clubsData.GetData(2));
        }
        void SetOponents()
        {
            oponentsOn = true;
            oponentScreen.gameObject.SetActive(true);
            Data.Instance.matchData.totalCharacters_team1 = oponents.Count;
            int posID = levelData.charactersPositions;
            if (Data.Instance.charactersPositions.team1.all.Length <= posID)
                posID = 0;
           
            if (Data.Instance.mode == Data.modes.PVP)
            {
                List<DBCharacterData> charactersData = Data.Instance.pvpData.GetCharactersData();
                CharactersPositions.PlayerPositionData positions = Data.Instance.charactersPositions.GetPvpOpponentPositionData();
                positionsUIManager_team2.Init(positions.ToPositions(), charactersData, 2);
                Data.Instance.matchData.AddOponentTeam(charactersData);
            }
            else
            {
                CharactersPositions.PositionsData data = Data.Instance.charactersPositions.team1.all[posID];
                positionsUIManager_team2.Init(data, oponents, 2);
                Data.Instance.matchData.AddOponentTeam(oponents);
            }
        }
        void ResetScreens()
        {
            positionsUIManager.Reset();
            replaceScreen.gameObject.SetActive(false);
        }

        public AnimationClip drawClip;
        public AnimationClip win1Clip;
        public AnimationClip win2Clip;
        void OnTeamPowerRefresh()
        {
            int team1 = positionsUIManager.GetTotalStatsForCurrentPlayers();
            int team2 = positionsUIManager_team2.GetTotalStatsForCurrentPlayers();
            bool hasChanged = teamPowerUI1.GetTotalStats() != team1 || teamPowerUI2.GetTotalStats() != team2;
            if (!hasChanged)
                return;
            teamPowerUI1.Init(team1, TeamPowerUI.types.WIN);
            teamPowerUI2.Init(team2, TeamPowerUI.types.WIN);
            Data.Instance.matchData.dataOnInit.myTeamPower = team1;

            if (team1 > team2)
                teamPowerAnim.clip = win1Clip;
            else if (team2 > team1)
                teamPowerAnim.clip = win2Clip;
            else
                teamPowerAnim.clip = drawClip;

            //  print("OnTeamPowerRefresh anim: " + teamPowerAnim.clip.name);
            teamPowerAnim.Play();
        }
        public void SetTeamNames()
        {
            if (Data.Instance.isMobile)
            {
                string teamName = Data.Instance.myTeam.teamName;
                teamNames[0].text = teamName;
                teamNames[1].text = levelData.name;
            }
            else
            {
                int team1 = (int)Data.Instance.settings.selectedTeams[0];
            }
        }
        void EnergyLoop()
        {
            if (Data.Instance.energySystem.GetEnergyAvailable() <= 0)
                Invoke("EnergyLoop", 0.25f);
            else
                InitMyTeamSelector();
        }
        void OnInit()
        {            
            rewardAsset.SetActive(true);
            CharactersPositions.PlayerPositionData positions = Data.Instance.charactersPositions.GetPlayerPositionData();
            positionsUIManager.Init(positions.ToPositions(),positions.ToCharData(positions), 1);          
        }
      
        public void Go()
        {
            AudioManager.Instance.PlaySoundOneShot("ui", "ui/ui_ready");
            Events.OnSkipOff();
            Data.Instance.energySystem.GameInit();
            playBtn.interactable = false;
            Invoke("GotoGameIntro", 1f);
            Data.Instance.ui.SetBackButton(false);
        }

        void GotoGameIntro() {
            Data.Instance.matchData.SetMyPosition(myTeamPositionID);
            Data.Instance.LoadLevel("GameIntro");
        }

        public void ShowCharacters(bool isGoalKeeper)
        {
            ResetScreens();
            replaceScreen.gameObject.SetActive(true);
            this.isGoalKeeper = isGoalKeeper;
            ReplaceScreen(false);
        }
        public void Filter(bool onlyGoalkeepers)
        {
            ShowCharacters(onlyGoalkeepers);
        }
        public void OnSelectCharacter(DBUserData.DBCharacterData uData)
        {
            this.uniqueID = uData.id;
            this.isGoalKeeper = uData.IsGoalkeeper();
           // Events.OpenCharacterFullCard(cData, OnBackToScreen);
            backgroundImage.gameObject.SetActive(false);
            replaceScreen.SetActive(false);
            stadiumContainer.gameObject.SetActive(false);
        }
        public void OnSelectCharacterForReplace(int uniqueID)
        {
            if (oponentsOn) return;
            DBUserData.DBCharacterData dbUserData = DB.DBManager.Instance.DbUserData.data.GetPlayerByID(uniqueID);
            print("cData.uniqueID " + dbUserData.id);
            this.uniqueID = dbUserData.id;
            this.isGoalKeeper = dbUserData.IsGoalkeeper();
            myTeamTabs.OnReplaceMoment(dbUserData);
            ReplaceScreen(true);
            state = states.REPLACING;
        }
        void OnBackToScreen()
        {
            replaceScreen.SetActive(true);
            stadiumContainer.gameObject.SetActive(true);
            backgroundImage.gameObject.SetActive(true);
            Data.Instance.ui.SetBackButton(true, Back);
        }
        void ReplaceScreen(bool hideActives)
        {
            replaceScreen.gameObject.SetActive(hideActives);
            if (!hideActives) return;
            Utils.RemoveAllChildsIn(replaceContainer);

            List<DBUserData.DBCharacterData> all = Data.Instance.myTeam.GetCharacters(isGoalKeeper == true);
            all = DBCharacterData.SortCharacters(all, DBCharacterData.SortOrder.Stats);
            MyTeam myTeam = Data.Instance.myTeam;
            buttons = new List<CharacterButton>();
            InitCascade();
            id = 0;

            List<int> teamIDs = new List<int>();
            foreach (DBCharacterData ch in myTeam.GetSavedTeamFor(positionsUIManager_team2.all.Count))
                teamIDs.Add(ch.id);

            foreach (DBUserData.DBCharacterData characterData in all)
            {
                if (hideActives && teamIDs.Contains(characterData.id))//characterData.id == uniqueID)
                {
                    //hide this character
                }
                else
                    AddCard(characterData, isGoalKeeper);
            }
            StartCascade();
        }
        int id = 0;
        public void ShowAll()
        {
            positionsUIManager.Reset();
            replaceScreen.gameObject.SetActive(true);
            isGoalKeeper = false;
            Utils.RemoveAllChildsIn(replaceContainer);
            buttons = new List<CharacterButton>();
            InitCascade();
            List<DBUserData.DBCharacterData> all = Data.Instance.myTeam.GetCharacters(true);
            id = 0;
            foreach (DBUserData.DBCharacterData characterData in all)
                AddCard(characterData, true);

            all = Data.Instance.myTeam.GetCharacters(false);

            foreach (DBUserData.DBCharacterData characterData in all)
                AddCard(characterData, false);

            StartCascade();

        }
        void AddCard(DBUserData.DBCharacterData characterData, bool isGoalkeeper)
        {
            CharacterButton card = Instantiate(characterButton, replaceContainer);
            card.OnInit(characterData, isGoalkeeper);
            card.Init(id, OnCharacterCardClicked);
            card.transform.localScale = Vector2.one;
            AddToCascade(card);
            buttons.Add(card);
            id++;
        }
        public void CloseReplace()
        {
            replaceScreen.gameObject.SetActive(false);
            oponentScreen.gameObject.SetActive(true);
            ReplaceOff();
        }
        void OnCharacterCardClicked(int buttonID)
        {
            if (state == states.REPLACING)
                ReplaceTo(buttons[buttonID].dbCharacterData.id);
            else
                OnSelectCharacter(buttons[buttonID].dbCharacterData);
        }
        void ReplaceTo(int id_to)
        {
            int formationQty = positionsUIManager.all.Count;
            DB.DBManager.Instance.DbUserData.data.ReplaceOnSelectedTeam(this.uniqueID, id_to, formationQty);
            Data.Instance.matchData.AddRealTeam(formationQty);

            OnInit();

            ReplaceOff();
            Data.Instance.charactersPositions.SavePlayerPositionData(positionsUIManager);
        }
        public void ReplaceOff()
        {
            GetComponent<ReplaceSignal>().SetState(false);
            replaceScreen.gameObject.SetActive(false);
            state = states.EDITING;
            positionsUIManager.Reset();
            Events.OnTeamPowerRefresh();
        }
        public void Back()
        {
            //if(Data.Instance.mode == Data.modes.PVP
            //    || state == states.EDITING
            //    || state == states.LEVELS)
            //    Data.Instance.LoadLevel("MainMenu");
            //else  
            print("BACK " + state + oponentsOn);
            if (state == states.CUPS)
            {
                Data.Instance.LoadLevel("MainMenu");
            }
            else if(state == states.LEVELS)
            {
                state = states.CUPS;
                GetComponent<CupsLevels>().OnBack();
            }else  if (state == states.PLAYING)
            {
                if (!oponentsOn) // si estas en SWAP mode:
                {
                    Goto(false);
                }
                else
                {
                    state = states.LEVELS;
                    GetComponent<CupsScreen>().ShowLevels();
                }
            }
            //else if(state == states.LEVELS)
            //{
            //    GetComponent<CupsScreen>().ShowCupsScreen();
            //    stadiumContainer.gameObject.SetActive(false);
            //}
            else if (!oponentsOn)
                Goto(false);
            else
                Data.Instance.LoadLevel("MainMenu");
            

        }
        public void Goto(bool gotoMyTeam)
        {

            AudioManager.Instance.PlaySoundOneShot("ui", "ui/ui_click", false);

            if (gotoMyTeam)
            {
                Events.CheckTip(Game.Tutorial.TipsManager.Types.REPLACE_CHARACTERS, null);
                oponentsOn = false;
                AudioManager.Instance.PlaySound("common", "ui/ui_transicion", false);
                anim.Play("vs_to_myTeam");
                GetComponent<ReplaceSignal>().Show(true);
                GetComponent<ReplaceSignal>().SetState(false);
            }
            else
            {
                if (state == states.REPLACING) ResetScreens();
                replaceScreen.SetActive(false);
                GetComponent<ReplaceSignal>().Show(false);
                oponentsOn = true;
                AudioManager.Instance.PlaySound("common", "ui/ui_transicion", false);
                anim.Play("myTeam_to_vs");
                state = states.PLAYING;
            }            

            AudioManager.Instance.PlaySoundOneShot("ui", "ui/click");
        }

        public void Randomize() {
            Events.OnPopup("Coming soon...", null);
        }

        public void Compare() {
            Events.OnPopup("Coming soon...", null);
        }

        public void Help() {
            Events.OnPopup("Coming soon...", null);
        }

        void InitStadium()
        {
            Utils.RemoveAllChildsIn(stadiumContainer);
            StadiumsData stadiumsData = StadiumsData.Instance;
            GameObject asset = stadiumsData.active.GetAssetBySelectedSize().asset;
            Instantiate(asset, stadiumContainer);
        }
        void BuyEnergyClicked(int id)
        {
            Events.BuyEnergyPopup(true);
        }
    }
}