using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Fulbo.UI
{
    public class TeamPowerUI : MonoBehaviour
    {
        [SerializeField] Text field;
        int totalStats;
        public enum types
        {
            WIN,
            LOSE,
            DRAW
        }
        public void Init(int totalStats, types TYPE)
        {
            this.totalStats = totalStats;
            field.text = Utils.FormatNumbers(totalStats, false);
        }

        public int GetTotalStats() {
            return totalStats;
        }
    }
}
