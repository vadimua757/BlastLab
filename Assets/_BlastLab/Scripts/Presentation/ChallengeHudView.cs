using System;
using BlastLab.Application;
using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// HUD of a challenge level: level name, charges left, targets knocked down / needed, and Retry.
    /// Texts change only when the session reports a change, and come from strings prepared when the level loads,
    /// so playing does not allocate.
    /// </summary>
    public sealed class ChallengeHudView : MonoBehaviour
    {
        [SerializeField] private Text nameText;
        [SerializeField] private Text chargesText;
        [SerializeField] private Text targetsText;
        [SerializeField] private Button retryButton;

        private ChallengeSession session;
        private string[] chargeLabels = Array.Empty<string>();
        private string[] targetLabels = Array.Empty<string>();
        private int shownCharges = -1;
        private int shownTargets = -1;
        private bool listening;

        /// <summary>The Retry button: back to placing charges with the start structure.</summary>
        public event Action RetryClicked;

        public string ChargesLabel => chargesText != null ? chargesText.text : string.Empty;
        public string TargetsLabel => targetsText != null ? targetsText.text : string.Empty;
        public Button RetryButton => retryButton;

        /// <summary>Follows a level's session (a new one for every loaded level).</summary>
        public void Bind(ChallengeSession challengeSession, string displayName)
        {
            Unbind();
            session = challengeSession ?? throw new ArgumentNullException(nameof(challengeSession));
            if (!listening && retryButton != null)
            {
                retryButton.onClick.AddListener(OnRetry);
                listening = true;
            }

            var spec = session.Spec;
            chargeLabels = new string[spec.MaxCharges + 1];
            for (var i = 0; i < chargeLabels.Length; i++) chargeLabels[i] = i == 1 ? "1 charge left" : $"{i} charges left";
            targetLabels = new string[spec.TargetCount + 1];
            for (var i = 0; i < targetLabels.Length; i++) targetLabels[i] = $"Targets {i}/{spec.RequiredTargets}";

            if (nameText != null) nameText.text = displayName;
            shownCharges = -1;
            shownTargets = -1;
            session.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            Unbind();
            if (listening && retryButton != null) retryButton.onClick.RemoveListener(OnRetry);
        }

        private void Unbind()
        {
            if (session != null) session.Changed -= Refresh;
            session = null;
        }

        private void Refresh()
        {
            if (session == null) return;
            // While planning: limit minus placed; during and after an attempt: limit minus what the launch spent.
            var charges = Mathf.Clamp(session.ChargesLeft, 0, chargeLabels.Length - 1);
            if (charges != shownCharges && chargesText != null)
            {
                shownCharges = charges;
                chargesText.text = chargeLabels[charges];
            }

            var targets = Mathf.Clamp(session.TargetsDestroyed, 0, targetLabels.Length - 1);
            if (targets != shownTargets && targetsText != null)
            {
                shownTargets = targets;
                targetsText.text = targetLabels[targets];
            }
        }

        private void OnRetry() => RetryClicked?.Invoke();
    }
}
