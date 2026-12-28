using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Fulbo.Onboarding;

namespace Fulbo.UI
{
    public class CupsLevels : MonoBehaviour
    {
        [SerializeField] GameObject[] tiersBG;
        [SerializeField] Transform container;
        [SerializeField] Transform cupContainer;
        [SerializeField] CupLevelButton button;
        [SerializeField] Scrollbar scroll;
        [SerializeField] Text cupField;
        List<CupLevelButton> buttons;
        CupsScreen cupsScreen;
        [SerializeField] ButtonCustom cupsButton;
        [SerializeField] ButtonCustom beginCupButton;
        [SerializeField] Animator cupAnimator;
        [SerializeField] Text livesField;
        LevelData nextLevelData;
        DB.DBCupsData cups;
        int levelsPlayed;

        float scrollValue = 0;
        int activeID;
        int totalLevels;
        public float scrollAutoSpeed = 0.7f;

        public states state;
        public enum states
        {
            WAITING,
            AUTOMATIC_SCROLL,
            IDLE
        }

        void SetInitialScrollPos()
        {
            state = states.WAITING;
            CancelInvoke();
            scrollValue = (float)activeID / ((float)totalLevels - 1);
            Invoke("InitScroll", 0.5f);
            scroll.value = 1;
            scroll.interactable = false;
        }
        void InitScroll()
        {
            state = states.AUTOMATIC_SCROLL;
        }
        private void Update()
        {
            if (state == states.WAITING)
            {
                scroll.value = 1; return;
            }
            if (state != states.AUTOMATIC_SCROLL) return;

            scroll.value -= scrollAutoSpeed * Time.deltaTime;
            if (scroll.value <= scrollValue)
            {
                state = states.IDLE;
                scroll.value = scrollValue;
                scroll.interactable = true;
            }
        }
        public void EndCup()
        {
            print("end cup");
            levelsPlayed = 0;
            nextLevelData = null;
        }
        void LevelsClicked(int id)
        {
            cupsScreen.ShowCupsScreen();
        }
        public void Init(CupsScreen cupsScreen, int cupID, int tier)
        {
            levelsPlayed = 0;
            cupsButton.Init(0, LevelsClicked, Data.Instance.texts.Get("end_cup"));
            for (int a = 1; a < 3 + 1; a++)
            {
                if (tier == a)
                    tiersBG[a - 1].SetActive(true);
                else
                    tiersBG[a - 1].SetActive(false);
            }
            CupsData.CupData c = CupsData.Instance.GetCup(cupID);

            cupField.text = CupsData.Instance.GetCupData(cupID, tier).cup_name;
            livesField.text = c.life + "x";

            GameObject go = c.GetAssetCup();
            Utils.RemoveAllChildsIn(cupContainer);
            if (go != null)
            {
                GameObject cupNew = Instantiate(go, cupContainer);
                cupNew.transform.localPosition = Vector2.zero;
                cupNew.transform.localScale = Vector2.one;
                CupsData.Instance.AddTier(cupNew, tier);
            }

            this.cupsScreen = cupsScreen;
            buttons = new List<CupLevelButton>();
            Utils.RemoveAllChildsIn(container);
            int id = 0;
            cups =  DB.DBManager.Instance.DbUserData.data.gameData.cups;
            int levelID = cups.GetLevelActiveID();
            bool unlockNext = false;
            List<LevelData> arr = CupsData.Instance.GetAllLevelsFromCup(cupID, tier);
            totalLevels = arr.Count;
            DB.DBCupsData.DBCupData cup = cups.GetCup(cupID, tier);

            if (cup != null && cup.levels.Count >0)
                levelsPlayed = cup.levels.Count;

            print("levelsPlayed:" + levelsPlayed);

            beginCupButton.gameObject.SetActive(true);


            if (cupsScreen.IsStillPlayingFirstCup())
                cupsButton.gameObject.SetActive(false);
            else if (levelsPlayed > 0)
                cupsButton.gameObject.SetActive(true);
            else 
                cupsButton.gameObject.SetActive(false);

           

            foreach (LevelData ld in arr)
            {
                //Debug.Log("cupID:" + cupID + " tier:" + ld.tier + " levelID:" + levelID + " cupID: " + ld.cupID + " id:" + ld.id + " unlockNext:" + unlockNext);
                DB.DBCupsData.DBCupLevelData cupData = cups.GetLevelDataForCup(cupID, tier, ld.id);
                CupLevelButton b = Instantiate(button, container);
                b.Init(id, Clicked);

                CupLevelButton.typesButton type;
                if (id == 0)
                    type = CupLevelButton.typesButton.FIRST;
                else if (id == arr.Count-1)
                    type = CupLevelButton.typesButton.LAST;
                else
                    type = CupLevelButton.typesButton.COMMON;

                bool won = cups.GetTimesWon(cupID, tier) > 0;
                
                b.Init(ld, arr.Count-id, type, won);

                buttons.Add(b);

                if (cupData != null)
                    b.SetResults(cupData.score, cupData.opp_score);

                if ((cupData == null || levelID == 0) && id == 0)
                {
                    nextLevelData = ld;
                    b.SetState(CupLevelButton.states.ACTIVE);
                    scrollValue = 0;
                    activeID = id;
                }
                else if (unlockNext)
                {
                    nextLevelData = ld;
                    b.SetState(CupLevelButton.states.ACTIVE);
                    unlockNext = false;
                    activeID = id;
                }
                else if (levelID == ld.id)
                {
                    activeID = id;
                    if (cupData == null)
                    {
                        nextLevelData = ld;
                        b.SetState(CupLevelButton.states.ACTIVE);
                        unlockNext = false;
                    }
                    else
                    {
                        if (cupData.opp_score < cupData.score)
                        {
                            b.SetState(CupLevelButton.states.PLAYED);
                            unlockNext = true;
                        }
                        else if (cupData.opp_score == cupData.score)
                        {
                            b.SetState(CupLevelButton.states.DRAW);
                            nextLevelData = ld;
                        }
                        else
                        {
                            nextLevelData = ld;
                            b.SetState(CupLevelButton.states.LOST);
                        }
                    }
                }               
                else if ((levelID > ld.id))
                {
                    if (cupData == null)
                        b.SetState(CupLevelButton.states.BLOCKED);
                    else
                    {
                        b.SetState(CupLevelButton.states.PLAYED);
                    }
                }
                else
                    b.SetState(CupLevelButton.states.BLOCKED);

                if (Data.Instance.onBoardingManager.IsBoardingStep(OnBoardingManager.BoardingStepStates.FIRST_MATCH_PLAYED) && (b.state== CupLevelButton.states.ACTIVE || b.state == CupLevelButton.states.LOST) && !DB.DBManager.Instance.DbUserData.data.gameData.levelsOnFirstMatchPlayedSign) {
                    Instantiate(Data.Instance.onBoardingManager.pointer_prefab, b.transform);
                    Data.Instance.onBoardingManager.ShowLevelsOnFirstMatchPlayed((x) => b.OnClick());
                }

                id++;
            }
            SetInitialScrollPos();

            beginCupButton.Init(0, (e) => PlayLevel(arr[activeID]));

          //  print("activeID " + activeID + " " + arr.Count);
           cupAnimator.Play("selected", 0, 0);
            if (levelsPlayed == 0)
                beginCupButton.SetText( Data.Instance.texts.Get("start_cup"));
            else if (activeID == arr.Count-1)
                beginCupButton.SetText(Data.Instance.texts.Get("last_match"));
            else
                beginCupButton.SetText(Data.Instance.texts.Get("next_match"));

        }
        public void OnBack()
        {
            if (levelsPlayed == 0)
                cupsScreen.ShowCupsScreen();
            else 
                Data.Instance.LoadLevel("MainMenu");
        }
        void Clicked(int id)
        {
            if (Data.Instance.energySystem.GetEnergyAvailable() <= 0)
            {
                Events.OpenOutOfEnergyPopup();
            }
            else
            {
                CupLevelButton b = buttons[id];
                PlayLevel(b.levelData);
            }
        }
        public void PlayAutomatically()
        {
            if (nextLevelData != null)
                PlayLevel(nextLevelData);
        }
        void PlayLevel(LevelData levelData)
        {
            if (Data.Instance.energySystem.GetEnergyAvailable() <= 0)
            {
                Events.OpenOutOfEnergyPopup();
                return;
            }
            int opponentsCount = levelData.oponents.Count;
            int myTeamCount = DB.DBManager.Instance.DbUserData.data.players_characters.Count+1;


            if (opponentsCount > myTeamCount)
            {
                string v = Data.Instance.texts.Get("dont_have_players_part1");
                v += " " + opponentsCount + " ";
                v += Data.Instance.texts.Get("players").ToLower();
                Events.OnPopup(v, null);

                Debug.Log("Cant Play opponentsCount:" + opponentsCount + " myTeamCount:" + myTeamCount);

                Dictionary<string, object> param = new Dictionary<string, object>();
                param["need"] = opponentsCount;
                param["have"] = myTeamCount;
                Events.OnTrack("DontHaveEnoughPlayers", param);
            }
            else
            {
                DB.DBCupsData.DBCupData d = cups.GetCup(levelData.cupID, levelData.tier);

                if (d == null || d.levels.Count == 0)
                    CupsData.Instance.InitCup(levelData.cupID, levelData.tier);

                AudioManager.Instance.PlaySoundOneShot("ui", "ui/ui_play_now");
                Data.Instance.matchData.InitLevel(levelData);

                if(d == null)  GetComponent<StoryTeamSelector>().InitMyTeamSelector(true);
                else  GetComponent<StoryTeamSelector>().InitMyTeamSelector(d.levels.Count == 0);

                cupsScreen.Close();
            }
        }
    }
}
