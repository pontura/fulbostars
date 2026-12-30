using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Fulbo.Game
{
    public class BallTrajectory : MonoBehaviour
    {
        [SerializeField] GameObject asset;
        Ball ball;
        Rigidbody ballRigidbody;
        bool calculated;
        Vector3 destination;
        public bool DEBUG;

        public void Init()
        {
            ball = GameManager.Instance.ball;
            ballRigidbody = GameManager.Instance.ball.rb;
            Loop();
            if (!DEBUG && asset != null) Destroy(asset.gameObject);
            else if(asset != null)
                asset.SetActive(true);
        }
        void Loop()
        {
            calculated = false;
            Invoke("Loop", 0.15f);
            if (ball.character != null) return;

            calculated = true;
            Vector3 pos = ball.transform.position;
            Vector3 vel = ballRigidbody.linearVelocity;
            destination = pos;
            if (vel.y >= 0) return; // subiendo o quieta: todavía no hay caída que proyectar

            float dt = Time.fixedDeltaTime;
            Vector3 gravityStep = Physics.gravity * dt;
            float drag = Mathf.Clamp01(1.0f - (ballRigidbody.linearDamping * dt));
            int maxIterations = Mathf.RoundToInt(8f / dt);
            for (int i = 0; i < maxIterations; i++)
            {
                vel = (vel + gravityStep) * drag;
                pos += vel * dt;
                if (pos.y <= 2.5f)
                {
                    destination = pos;
                    destination.y = 0;
                    if (DEBUG && asset) asset.transform.position = destination;
                    break;
                }
            }
        }
        public Vector3 GetPosition()
        {
            if (ball.character != null) return ball.transform.position;
            if(!calculated)
            {
               // Debug.Log("___PROJECTION NOT CALCULATED YET: ");
                return ball.transform.position;
            }
           // Debug.Log("PROJECTION:" + destination);
            return destination;
        }
    }
}