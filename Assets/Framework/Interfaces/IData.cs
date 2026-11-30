
using UnityEngine;

namespace Framework.Interfaces
{ 
    public interface IData
    {
        T AssemblyData<T> (string data);
        T GetData<T> ();
        bool SaveData<T> (T data);
        bool ValidateData<T> (T data);
    }
}