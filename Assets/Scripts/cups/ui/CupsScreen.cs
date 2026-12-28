using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Fulbo.Onboarding;

namespace Fulbo.UI
{
    public class CupsScreen : MonoBehaviour
    {
        [SerializeField] GameObject panel;
        [SerializeField] GameObject cupsScreen;
        [SerializeField] GameObject levelsScreen;
        [SerializeField] CupsLevels levels;
        [SerializeField] CupsSelector cupsSelector;
        [SerializeField] CupsTiersSelector cupsTiersSelector;
        StoryTeamSelector myTeamSelector;
        int cupID;
        bool isStillPlayingFirstCup;
        DB.DBCupsData cups;

        void Start()
        {
            myTeamSelector = GetComponent < StoryTeamSelector>();
            
            levels = GetComponent<CupsLevels>();
            cupsSelector = GetComponent<CupsSelector>();
            OnBoarding();
            cups = DB.DBManager.Instance.DbUserData.data.gameData.cups;

            Data.Instance.ui.SetLifes(cups.GetActiveCupData() != null);

            bool showLevels = !Data.Instance.onBoardingManager.IsBoardingStepDone(OnBoardingManager.BoardingStepStates.DAILY_REWARDS_OPENED);
                isStillPlayingFirstCup = cups.IsStillPlayingFirstCup();
            print("showLevels " + showLevels);
            if (showLevels)
            {
                int cupID = CupsData.Instance.all[0].id;
                int tier = 1;
                int levelID;

                if (cups.cupsPlayed.Count > 0 && cups.cupsPlayed[0].levels.Count > 0)
                    levelID = cups.cupsPlayed[0].levels[cups.cupsPlayed[0].levels.Count - 1].levelID;
                else
                    levelID = CupsData.Instance.GetAllLevelsFromCup(cupID, tier)[0].id;

                print("CupsScreen cup:" + cupID + " tier:" + tier + " levelID:" + levelID);

                LevelData ld = CupsData.Instance.GetLevelData(cupID, tier, levelID);
                Data.Instance.matchData.InitLevel(ld);

                InitLevel(CupsData.Instance.all[0].id, 1);
                
            }
            else if (CupsData.Instance.force_open_cupID != 0)
            {
                print(CupsData.Instance.jumpAutomaticallyToTheMatch + "___force_open_cupID " + CupsData.Instance.force_open_cupID + " force_open_tier " + CupsData.Instance.force_open_tier);
                InitLevel(CupsData.Instance.force_open_cupID, CupsData.Instance.force_open_tier);
                if(CupsData.Instance.jumpAutomaticallyToTheMatch)
                {
                    levels.PlayAutomatically();
                    CupsData.Instance.jumpAutomaticallyToTheMatch = false;
                }
            }
            else
                ShowCups();
        }
        public bool IsStillPlayingFirstCup()
        {
            return isStillPlayingFirstCup;
        }
        public void ShowCupsScreen()
        {
            LevelData ld = Data.Instance.matchData.levelData;
            int cupID = ld.cupID;
            int tier = ld.tier;
            int totalMatches = cups.GetTotalMatchesPlayedForCup(cupID, tier);
            if (totalMatches > 0)
                Events.OnConfirmPanel(Data.Instance.texts.Get("exit_cup_title"), Data.Instance.texts.Get("exit_cup_text"), OnConfirm, "confirm", "cancel");
            else
            {
                DB.DBManager.Instance.DbUserData.data.gameData.cups.ResetProgress();
                OnConfirm(true);
            }
        }
        void OnConfirm(bool exit)
        {
            if (exit)
            {
                levels.EndCup();
                CupsData.Instance.EndCup();
                Data.Instance.ui.SetLifes(false);
                ShowCups();
            }
        }
        void ShowCups()
        {
            myTeamSelector.state = StoryTeamSelector.states.CUPS;
            CupsData.Instance.ForceOpen(0, 0);
            cupsScreen.SetActive(true); 
            levelsScreen.SetActive(false);
            cupID = Data.Instance.matchData.levelData.cupID;
            panel.SetActive(true);
            cupsSelector.Init(this, cupID);
        }
       
        public void ShowLevels()
        {
           // print(" show levels");
            myTeamSelector.state = StoryTeamSelector.states.LEVELS;
            panel.SetActive(true);
            cupsScreen.SetActive(false);
            levelsScreen.SetActive(true);
        }  
        public void InitLevel(int cupID, int tier)
        {
            ShowLevels();
            levels.Init(this, cupID, tier);
            cupsTiersSelector.Init(this, cupID, tier);
        }
        public void Close()
        {
            panel.SetActive(false);
        }
        void OnBoarding()
        {
            //bool openAutomatic = Data.Instance.myTeam.CheckShortcutToSpecificLevel();

            //Debug.Log("openAutomatic " + openAutomatic);
            //if (openAutomatic)
            //{
            //    int levelID = (Data.Instance.matchData.levelData.id);

            //    Data.Instance.matchData.InitLevel(StoryModeData.Instance.GetLevelActual());
            //    GetComponent<StoryTeamSelector>().InitMyTeamSelector();
            //}
        }
    }
}
