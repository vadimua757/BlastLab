using BlastLab.Application;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// The challenge level list (a screen of the menu shell): one card per level in play order with the best stars,
    /// locked levels greyed out with a lock. Tapping an open level starts it; Back returns to the main menu.
    /// Refreshed when the screen opens and when progress improves. Shown and hidden by <see cref="ShellView"/>.
    /// </summary>
    public sealed class ChallengeSelectView : MonoBehaviour
    {
        [SerializeField] private ChallengeCardView[] cards;
        [SerializeField] private Button backButton;

        private GameFlow flow;
        private ChallengeCatalogConfig config;
        private ChallengeProgressService progress;

        public int CardCount => cards != null ? cards.Length : 0;

        public ChallengeCardView Card(int index) => cards[index];

        public void Initialize(GameFlow gameFlow, ChallengeCatalogConfig catalogConfig, ChallengeProgressService progressService)
        {
            flow = gameFlow;
            config = catalogConfig;
            progress = progressService;

            flow.States.StateChanged += OnStateChanged;
            progress.Changed += Refresh;
            if (backButton != null) backButton.onClick.AddListener(OnBack);
            Refresh();
        }

        private void OnDestroy()
        {
            if (flow == null) return;
            flow.States.StateChanged -= OnStateChanged;
            progress.Changed -= Refresh;
            if (backButton != null) backButton.onClick.RemoveListener(OnBack);
        }

        /// <summary>Rebinds every card from the catalog and the saved progress.</summary>
        public void Refresh()
        {
            if (progress == null || cards == null) return;
            var levels = config.Levels;
            for (var i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                if (card == null) continue;
                var shown = i < levels.Count && levels[i] != null;
                if (card.gameObject.activeSelf != shown) card.gameObject.SetActive(shown);
                if (!shown) continue;
                var level = levels[i];
                card.Bind(i, level.DisplayName, progress.BestStars(level.Id), progress.IsUnlocked(i), OnCardClicked);
            }
            if (levels.Count > cards.Length)
                Debug.LogWarning($"ChallengeSelectView: {levels.Count} levels but only {cards.Length} cards (BlastLab ▸ UI ▸ Apply UI Kit to Scenes).", this);
        }

        private void OnStateChanged(GameState from, GameState to)
        {
            if (to == GameState.ChallengeSelect) Refresh();
        }

        private void OnCardClicked(int index)
        {
            var levels = config.Levels;
            if (index < 0 || index >= levels.Count || !progress.IsUnlocked(index)) return;
            flow.TryEnterChallenge(levels[index].Id);
        }

        private void OnBack() => flow.TryCloseChallengeSelect();
    }
}
