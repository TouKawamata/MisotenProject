using System;
using System.Collections.Generic;
using UnityEngine;

// HUD を視線に少し遅れて追従させる（ヘルメットに映した表示が、頭の動きに置いていかれる感じ）。
// カメラの向きの変化と、上下左右の移動の両方を見て、HUD をその反対側へ少しずらし、ばねのように元の位置へ戻す。
// 指定した Canvas の子を、再生開始時に作る入れ物（画面全体の大きさ）にまとめて入れ、その入れ物だけを動かす。
// そのため Prefab や配置は変えずに使える。再生開始より後に Canvas の直下へ足された UI は動かない。
// カメラ（CameraController）が動いた後に計算するため、実行順を遅くしてある。
[DefaultExecutionOrder(1000)]
public class HelmetHudLag : MonoBehaviour {
	[Serializable]
	private class Target {
		[Tooltip("動かす Canvas（RaceHUD など）")]
		public Canvas Canvas;
		[Tooltip("ずれる量の割合。1で基本どおり、0で動かない。奥の層ほど小さくすると奥行きが出る")]
		[Range(0f, 2f)] public float Amount = 1f;
		[NonSerialized] public RectTransform Root;
	}

	[Tooltip("動かす Canvas の一覧")]
	[SerializeField] private List<Target> _targets = new List<Target>();
	[Tooltip("動きを見るカメラ。未指定なら Camera.main")]
	[SerializeField] private Camera _camera;

	[Header("カメラの向きの変化")]
	[Tooltip("カメラの向きの遅れ1度あたりのずれ（Canvas の単位。1920x1080 基準なら px）")]
	[SerializeField, Range(0f, 40f)] private float _offsetPerDegree = 8f;
	[Tooltip("遅れた向きが今の向きに追いつく速さ。小さいほど大きく遅れる")]
	[SerializeField, Range(0.5f, 30f)] private float _rotationFollowSpeed = 8f;

	[Header("上下左右の移動")]
	[Tooltip("上下左右の速さ 1m/秒 あたりのずれ（Canvas の単位）")]
	[SerializeField, Range(0f, 20f)] private float _offsetPerSpeed = 3f;
	[Tooltip("速さをならす時間（秒）。カメラの揺れで HUD が細かく震えるときは大きくする")]
	[SerializeField, Range(0f, 0.5f)] private float _velocitySmoothTime = 0.08f;

	[Header("全体")]
	[Tooltip("ずれの上限（Canvas の単位）")]
	[SerializeField, Range(0f, 300f)] private float _maxOffset = 60f;
	[Tooltip("ずれが目標に落ち着くまでの時間（秒）。大きいほどふわっと動く")]
	[SerializeField, Range(0.01f, 1f)] private float _smoothTime = 0.15f;

	// 今のずれ（確認用。#6 の揺れなどはここに足す予定）
	public Vector2 CurrentOffset => _offset;

	// 今フレームだけ HUD のずれを足す（Canvas の単位）。HelmetHudImpulse などが毎フレーム呼ぶ。複数から呼ぶと足し合わされる
	public void AddOffset(Vector2 offset) {
		_extraOffset += offset;
	}

	// 今フレームだけ HUD の大きさの変化を足す（0.05 で 5% 大きく、-0.05 で 5% 小さく）
	public void AddScale(float scale) {
		_extraScale += scale;
	}

	private Vector2 _extraOffset;
	private float _extraScale;
	private Quaternion _laggedRotation;
	private Vector3 _previousPosition;
	private Vector2 _smoothedVelocity;
	private Vector2 _velocitySmoothing;
	private Vector2 _offset;
	private Vector2 _offsetVelocity;
	private bool _hasPrevious;

	private void Awake() {
		foreach (var target in _targets) {
			if (target.Canvas != null) {
				target.Root = CreateRoot(target.Canvas);
			}
		}
	}

	private void OnEnable() {
		_hasPrevious = false;
	}

	private void OnDisable() {
		_offset = Vector2.zero;
		_offsetVelocity = Vector2.zero;
		_extraOffset = Vector2.zero;
		_extraScale = 0f;
		ApplyOffset();
	}

	private void LateUpdate() {
		UpdateLag();
		ApplyOffset();
		_extraOffset = Vector2.zero;
		_extraScale = 0f;
	}

	private void UpdateLag() {
		var targetCamera = _camera != null ? _camera : Camera.main;
		float dt = Time.deltaTime;
		if (targetCamera == null || dt <= 0f) {
			return;
		}

		Transform cameraTransform = targetCamera.transform;
		Quaternion rotation = cameraTransform.rotation;
		Vector3 position = cameraTransform.position;
		if (!_hasPrevious) {
			_laggedRotation = rotation;
			_previousPosition = position;
			_hasPrevious = true;
		}

		// 向き：遅れて追う向きと今の向きの差（度）。右を向くと、遅れた向きは左に残る
		_laggedRotation = Quaternion.Slerp(_laggedRotation, rotation, 1f - Mathf.Exp(-_rotationFollowSpeed * dt));
		Vector3 laggedForward = Quaternion.Inverse(rotation) * (_laggedRotation * Vector3.forward);
		float yaw = Mathf.Atan2(laggedForward.x, laggedForward.z) * Mathf.Rad2Deg;
		float pitch = Mathf.Atan2(laggedForward.y, new Vector2(laggedForward.x, laggedForward.z).magnitude) * Mathf.Rad2Deg;
		Vector2 rotationOffset = new Vector2(yaw, pitch) * _offsetPerDegree;

		// 移動：カメラから見た上下左右の速さ。前後の速さは使わない
		Vector3 localVelocity = Quaternion.Inverse(rotation) * ((position - _previousPosition) / dt);
		_previousPosition = position;
		_smoothedVelocity = Vector2.SmoothDamp(_smoothedVelocity, new Vector2(localVelocity.x, localVelocity.y), ref _velocitySmoothing, _velocitySmoothTime, Mathf.Infinity, dt);
		Vector2 moveOffset = -_smoothedVelocity * _offsetPerSpeed;

		Vector2 goal = Vector2.ClampMagnitude(rotationOffset + moveOffset, _maxOffset);
		_offset = Vector2.SmoothDamp(_offset, goal, ref _offsetVelocity, _smoothTime, Mathf.Infinity, dt);
	}

	private void ApplyOffset() {
		Vector2 offset = _offset + _extraOffset;
		foreach (var target in _targets) {
			if (target.Root != null) {
				target.Root.anchoredPosition = offset * target.Amount;
				target.Root.localScale = Vector3.one * Mathf.Max(0.01f, 1f + _extraScale * target.Amount);
			}
		}
	}

	// Canvas の子を、画面全体の大きさの入れ物にまとめて入れる（並び順は保つ）
	private static RectTransform CreateRoot(Canvas canvas) {
		Transform canvasTransform = canvas.transform;
		var children = new List<Transform>();
		for (int i = 0; i < canvasTransform.childCount; i++) {
			children.Add(canvasTransform.GetChild(i));
		}

		var rootObject = new GameObject("HelmetHudLag_Root", typeof(RectTransform));
		var root = (RectTransform)rootObject.transform;
		root.SetParent(canvasTransform, false);
		root.anchorMin = Vector2.zero;
		root.anchorMax = Vector2.one;
		root.pivot = new Vector2(0.5f, 0.5f);
		root.offsetMin = Vector2.zero;
		root.offsetMax = Vector2.zero;
		rootObject.layer = canvas.gameObject.layer;

		foreach (var child in children) {
			child.SetParent(root, false);
		}
		return root;
	}
}
