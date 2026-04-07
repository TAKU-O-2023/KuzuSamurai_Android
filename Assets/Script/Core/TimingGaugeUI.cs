using System;
using UnityEngine;
using KuzuSamurai.Combat;

namespace KuzuSamurai.UI
{
    public class TimingGaugeUI : MonoBehaviour
    {
        [Header("UI")]
        [SerializeField] RectTransform root;

        [Header("Shrink Ring")]
        [SerializeField] RectTransform scaleRoot;
        [SerializeField] float scaleFrom = 1.2f;
        [SerializeField] float scaleTo = 0.6f;

        [Header("Target Band")]
        [SerializeField] RectTransform outerMask;
        [SerializeField] RectTransform innerHole;

        [Header("Best (100%)")]
        [SerializeField] RectTransform bestCircle;

        [SerializeField] RectTransform marker;
        [SerializeField] float markerRadiusFrom = 200f;
        [SerializeField] float markerRadiusTo = 60f;
[SerializeField] GameObject activeDuringTiming; // 動いてる時だけ表示

        public int Priority { get; private set; }
        public event Action<TimingGaugeUI> OnFinished;

        public float LastSuccessQuality01 { get; private set; }

        TimingGaugeRequest _req;
        Camera _cam;

        float _t;
        bool _done;
        bool _inputHappened;
        public bool InputHappened => _inputHappened;

        public void Setup(TimingGaugeRequest req, Camera cam)
        {
            _req = req;
            _cam = cam;
            Priority = req.priority;

            _t = 0f;
            _done = false;
            _inputHappened = false;
            LastSuccessQuality01 = 0f;

            if (scaleRoot != null)
                scaleRoot.localScale = Vector3.one * scaleFrom;

            ApplyTargetBand();
            UpdateAnchor();
            UpdateMarker(0f);
        }

        void ApplyTargetBand()
        {
            if (outerMask == null || innerHole == null) return;

            float sf = Mathf.Clamp01(_req.successFrom01);
            float st = Mathf.Clamp01(_req.successTo01);

            float outerScale = Mathf.Lerp(scaleFrom, scaleTo, sf);
            float innerScale = Mathf.Lerp(scaleFrom, scaleTo, st);

            float max = Mathf.Max(outerScale, innerScale);
            float min = Mathf.Min(outerScale, innerScale);

            outerMask.localScale = Vector3.one * max;
            innerHole.localScale = Vector3.one * min;

            if (bestCircle != null)
            {
                float centerP = (sf + st) * 0.5f;
                float centerScale = Mathf.Lerp(scaleFrom, scaleTo, centerP);
                bestCircle.localScale = Vector3.one * centerScale;
                bestCircle.gameObject.SetActive(true);
            }
        }

        void Update()
        {
            if (_done) return;

            UpdateAnchor();

            _t += Time.deltaTime;
            float p01 = Mathf.Clamp01(_t / Mathf.Max(0.01f, _req.durationSec));

            if (scaleRoot != null)
            {
                float s = Mathf.Lerp(scaleFrom, scaleTo, p01);
                scaleRoot.localScale = Vector3.one * s;
            }

            UpdateMarker(p01);

            if (InputAcceptedThisFrame())
            {
                _inputHappened = true;
                JudgeInput(p01);
                return;
            }

            if (IsShrinkEnd(p01))
                FinishTimeout();
        }

        void JudgeInput(float p01)
        {            
            float from = Mathf.Min(_req.successFrom01, _req.successTo01);
            float to = Mathf.Max(_req.successFrom01, _req.successTo01);
            float grace = Mathf.Max(0f, _req.graceWidth01);

            // 例:
            // from=0.4 to=0.6 grace=0.01
            // 左ギリ  0.39～0.41
            // 通常    0.41～0.59
            // 右ギリ  0.59～0.61

            float leftGraceMin = from - grace;
            float leftGraceMax = from + grace;

            float rightGraceMin = to - grace;
            float rightGraceMax = to + grace;

            float normalMin = leftGraceMax;
            float normalMax = rightGraceMin;

            bool normalOk = (p01 >= normalMin && p01 <= normalMax);
            bool leftGraceOk = (p01 >= leftGraceMin && p01 < leftGraceMax);
            bool rightGraceOk = (p01 > rightGraceMin && p01 <= rightGraceMax);
            bool graceOk = leftGraceOk || rightGraceOk;

            if (normalOk)
            {
                LastSuccessQuality01 = CalcQuality(p01, normalMin, normalMax);
                FinishSuccess();
                return;
            }

            if (graceOk)
            {
                LastSuccessQuality01 = 0.1f;
                FinishGraceSuccess();
                return;
            }

            FinishMiss();
        }

        bool IsShrinkEnd(float p01)
        {
            if (scaleRoot != null)
                return scaleRoot.localScale.x <= scaleTo + 0.0001f;
            return p01 >= 1f;
        }

        float CalcQuality(float p, float from, float to)
        {
            float center = (from + to) * 0.5f;
            float half = Mathf.Max(0.0001f, (to - from) * 0.5f);
            float dist01 = Mathf.Abs(p - center) / half;
            return Mathf.Clamp01(1f - dist01);
        }

        void FinishSuccess()
        {
            if (_done) return;
            _done = true;

            _req.onSuccessWithQuality01?.Invoke(LastSuccessQuality01);
            _req.onSuccess?.Invoke();

                Freeze();

        }

        void FinishGraceSuccess()
        {
            if (_done) return;
            _done = true;

            _req.onGraceSuccessWithQuality01?.Invoke(LastSuccessQuality01);
            _req.onGraceSuccess?.Invoke();

                Freeze();

        }

        void FinishMiss()
        {
            if (_done) return;
            _done = true;

            _req.onMiss?.Invoke();

                Freeze();

        }

        void FinishTimeout()
        {
            if (_done) return;
            _done = true;

            _req.onTimeout?.Invoke();

            OnFinished?.Invoke(this);
            Destroy(gameObject);
        }

        public void Cancel()
        {
            //if (_done) return;
            //_done = true;

            OnFinished?.Invoke(this);
            Destroy(gameObject);
        }

        void UpdateAnchor()
        {
            if (root == null) return;

            Vector2 canvasPos;

            switch (_req.anchorType)
            {
                case GaugeAnchorType.FollowTransform:
                    if (_req.followTarget == null) return;
                    if (_cam == null) _cam = Camera.main;
                    {
                        Vector3 sp3 = _cam.WorldToScreenPoint(_req.followTarget.position + _req.worldOffset);
                        canvasPos = ScreenToAnchoredPosition(new Vector2(sp3.x, sp3.y)) + _req.uiOffset;
                    }
                    break;

                case GaugeAnchorType.WorldPosition:
                    if (_cam == null) _cam = Camera.main;
                    {
                        Vector3 sp3 = _cam.WorldToScreenPoint(_req.worldPos + _req.worldOffset);
                        canvasPos = ScreenToAnchoredPosition(new Vector2(sp3.x, sp3.y)) + _req.uiOffset;
                    }
                    break;

                case GaugeAnchorType.ScreenPosition:
                    canvasPos = ScreenToAnchoredPosition(_req.screenPos) + _req.uiOffset;
                    break;

                case GaugeAnchorType.UIRect:
                    if (_req.uiRect == null) return;
                    canvasPos = (Vector2)_req.uiRect.position + _req.uiOffset;
                    break;

                default:
                    return;
            }

            root.anchoredPosition = canvasPos;
        }

        Vector2 ScreenToAnchoredPosition(Vector2 screenPos)
        {
            if (root == null) return Vector2.zero;

            var canvas = root.GetComponentInParent<Canvas>();
            if (canvas == null) return screenPos;

            Camera cam = null;
            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                cam = canvas.worldCamera;

            RectTransform canvasRect = canvas.transform as RectTransform;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvasRect,
                screenPos,
                cam,
                out var localPos
            );

            return localPos;
        }

        bool InputAcceptedThisFrame()
        {
            if (_req.inputType == GaugeInputType.Tap || _req.inputType == GaugeInputType.HoldTick)
            {
                if (Input.GetMouseButtonDown(0)) return true;
                if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) return true;
            }
            return false;
        }

        void UpdateMarker(float p01)
        {
            if (marker == null) return;

            float r = Mathf.Lerp(markerRadiusFrom, markerRadiusTo, p01);
            marker.anchoredPosition = new Vector2(23f, r);
        }

        public void BringToFront()
        {
            transform.SetAsLastSibling();
        }

        void Freeze()
        {
                // 入力止める
    enabled = false;

    // 判定中のビジュアルを消す
    if (activeDuringTiming != null)
        activeDuringTiming.SetActive(false);
        }
    }
}