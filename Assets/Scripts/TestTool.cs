using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TestTool : MonoBehaviour
{
    public Transform control1;
    public Transform control2;
    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        if (control1 != null && control2 !=null)
        transform.position = (control1.position + control2.position) * 0.5f;
        transform.right = (control1.position - control2.position).normalized;
        transform.localScale = new Vector3((control1.position-control2.position).magnitude, 1f,1f);
    }
}
