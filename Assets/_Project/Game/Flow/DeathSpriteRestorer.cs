using System.Collections.Generic;
using UnityEngine;

namespace DebtDungeon.Game
{
    /// <summary>
    /// Puts back the sprites DeathEffects hid when a dead unit is reused (Chris/Claude, Dec 13).
    ///
    /// DeathEffects hides every sprite on a dying unit and plays a separate "ghost" copy instead. That was fine while
    /// dead units were destroyed. Since Larry's unit pool (PR #92) a dead unit is switched off and later switched back
    /// on as a new spawn, so its sprites stayed hidden: the unit was alive and could be hit, but nothing was drawn.
    ///
    /// DeathEffects adds this to the dead unit with the list of renderers it turned off. When the pool switches the
    /// unit off (OnDisable) and back on (OnEnable), those renderers are turned back on and this component removes
    /// itself. If the unit is destroyed instead, nothing happens. Only renderers that were on before death are
    /// restored, so things that start hidden (telegraph rings, an undamaged health bar) stay hidden.
    /// </summary>
    public class DeathSpriteRestorer : MonoBehaviour
    {
        private readonly List<SpriteRenderer> _hidden = new List<SpriteRenderer>();
        private bool _wasDisabled;

        /// <summary>Turns off each renderer that's currently on and remembers it.</summary>
        public void Hide(SpriteRenderer[] renderers)
        {
            foreach (SpriteRenderer sr in renderers)
            {
                if (sr != null && sr.enabled)
                {
                    sr.enabled = false;
                    _hidden.Add(sr);
                }
            }
        }

        private void OnDisable()
        {
            _wasDisabled = true;
        }

        private void OnEnable()
        {
            // OnEnable also runs when the component is first added; only a later re-enable means "reused"
            if (!_wasDisabled)
            {
                return;
            }

            foreach (SpriteRenderer sr in _hidden)
            {
                if (sr != null)
                {
                    sr.enabled = true;
                }
            }

            _hidden.Clear();
            Destroy(this);
        }
    }
}
