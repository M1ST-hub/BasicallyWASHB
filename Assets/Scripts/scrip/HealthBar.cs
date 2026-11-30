using UnityEngine;
using UnityEngine.UI;

public class HealthBar : MonoBehaviour
{
    public int maxHealth = 100; // Maximum health value
    public int currentHealth = 100; // Current health value
    public Image fillImage; // The bar's Image. If left empty, uses the Image on this object.

    private void Awake()
    {
        // The Bar's Fill Image slot was empty and its Image Type was "Simple", so the bar never moved.
        if (fillImage == null)
            fillImage = GetComponent<Image>();

        // fillAmount only does anything when the Image Type is Filled.
        if (fillImage != null && fillImage.type != Image.Type.Filled)
        {
            fillImage.type = Image.Type.Filled;
            fillImage.fillMethod = Image.FillMethod.Horizontal;
            fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        }
    }

    public void SetMaxHealth(int maxHealth)
    {
        this.maxHealth = maxHealth;
        UpdateFill();
    }

    public void SetHealth(int health)
    {
        this.currentHealth = health;
        UpdateFill();
    }

    private void UpdateFill()
    {
        if (fillImage != null && maxHealth > 0)
        {
            fillImage.fillAmount = (float)currentHealth / (float)maxHealth;
        }
    }
}
