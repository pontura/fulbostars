using Fulbo;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Purchasing.UI
{
    public class InAppPurchaseCoinButtonUI : Fulbo.UI.ButtonCustom
    {
        [SerializeField] Text titleField;
        [SerializeField] Text descField;
        [SerializeField] Text priceField;
        public int value;
        public int price;

        public void InitData(int value, string desc, string price)
        {
            this.value = value;
            if (titleField != null) titleField.text = Utils.FormatNumbers(value);
            if (priceField != null) priceField.text = price;
            if (descField != null) descField.text = desc;
        }
        public void InitData(int value, string desc, int price)
        {
            this.price = price;
            this.value = value;
            if (titleField != null) titleField.text = Utils.FormatNumbers(value);
            if (priceField != null) priceField.text = "" + Utils.FormatNumbers(price);
            if(descField != null) descField.text = desc;
        }
    }
}
