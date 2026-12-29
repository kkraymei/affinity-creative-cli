using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;

// .NET on macOS has no System.Web.Extensions. This covers exactly what the shared sources use, with the same
// types (Dictionary, object[], int/long/decimal/double), escaping, limits and exceptions as the Windows class.
namespace System.Web.Script.Serialization {
    internal sealed class JavaScriptSerializer {
        public int MaxJsonLength=2097152,RecursionLimit=100;
        public object DeserializeObject(string text){
            if(text==null)throw new ArgumentNullException("text");
            if(text.Length>MaxJsonLength)throw new ArgumentException("JSON length limit exceeded.");
            try{using(var d=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=RecursionLimit}))return Read(d.RootElement);}
            catch(JsonException e){throw new ArgumentException("Invalid JSON.",e);}
            catch(InvalidOperationException e){throw new ArgumentException("Invalid JSON text.",e);}
        }
        public T Deserialize<T>(string text){return (T)Bind(DeserializeObject(text),typeof(T));}
        public string Serialize(object value){
            var b=new StringBuilder();Write(b,value,1);
            if(b.Length>MaxJsonLength)throw new InvalidOperationException("JSON length limit exceeded.");
            return b.ToString();
        }
        static object Read(JsonElement e){
            switch(e.ValueKind){
                case JsonValueKind.Object:
                    var d=new Dictionary<string,object>();foreach(var p in e.EnumerateObject())d[p.Name]=Read(p.Value);return d;
                case JsonValueKind.Array:return e.EnumerateArray().Select(Read).ToArray();
                case JsonValueKind.String:return e.GetString();
                case JsonValueKind.True:return true;
                case JsonValueKind.False:return false;
                case JsonValueKind.Number:return Number(e.GetRawText());
                default:return null;
            }
        }
        static object Number(string s){
            var c=CultureInfo.InvariantCulture;int i;long l;decimal m;
            if(s.IndexOfAny(new[]{'.','e','E'})<0){
                if(Int32.TryParse(s,NumberStyles.AllowLeadingSign,c,out i))return i;
                if(Int64.TryParse(s,NumberStyles.AllowLeadingSign,c,out l))return l;
            }
            if(s.IndexOfAny(new[]{'e','E'})<0&&Decimal.TryParse(s,NumberStyles.Number,c,out m))return m;
            return Double.Parse(s,NumberStyles.Float,c);
        }
        static object Bind(object v,Type t){
            if(v==null){if(t.IsValueType)throw new InvalidOperationException("Null for a value type.");return null;}
            if(t.IsInstanceOfType(v))return v;
            if(t==typeof(long)&&v is int)return (long)(int)v;
            var a=v as object[];
            if(t.IsArray&&a!=null){var item=t.GetElementType();var r=Array.CreateInstance(item,a.Length);for(int i=0;i<a.Length;i++)r.SetValue(Bind(a[i],item),i);return r;}
            var d=v as Dictionary<string,object>;
            if(d==null||!t.IsClass||t==typeof(string))throw new InvalidOperationException("JSON type mismatch.");
            var made=Activator.CreateInstance(t,true);
            foreach(var p in t.GetProperties()){object x;if(p.CanWrite&&d.TryGetValue(p.Name,out x))p.SetValue(made,Bind(x,p.PropertyType));}
            return made;
        }
        void Write(StringBuilder b,object v,int depth){
            if(depth>RecursionLimit)throw new ArgumentException("JSON recursion limit exceeded.");
            var c=CultureInfo.InvariantCulture;
            if(v==null){b.Append("null");return;}
            if(v is string||v is char||v is Guid){Quote(b,v.ToString());return;}
            if(v is bool){b.Append((bool)v?"true":"false");return;}
            if(v is double){b.Append(((double)v).ToString("r",c));return;}
            if(v is float){b.Append(((float)v).ToString("r",c));return;}
            if(v is IConvertible){b.Append(((IConvertible)v).ToString(c));return;}
            var map=v as IDictionary;bool first=true;
            if(map!=null){
                b.Append('{');
                foreach(DictionaryEntry e in map){if(!first)b.Append(',');first=false;Quote(b,(string)e.Key);b.Append(':');Write(b,e.Value,depth+1);}
                b.Append('}');return;
            }
            var list=v as IEnumerable;
            if(list!=null){b.Append('[');foreach(object x in list){if(!first)b.Append(',');first=false;Write(b,x,depth+1);}b.Append(']');return;}
            b.Append('{');
            foreach(var p in v.GetType().GetProperties(BindingFlags.Public|BindingFlags.Instance)){
                if(!p.CanRead||p.GetGetMethod()==null||p.GetIndexParameters().Length!=0)continue;
                if(!first)b.Append(',');first=false;Quote(b,p.Name);b.Append(':');Write(b,p.GetValue(v,null),depth+1);
            }b.Append('}');
        }
        static void Quote(StringBuilder b,string s){
            b.Append('"');
            foreach(char c in s){
                switch(c){
                    case '\r':b.Append("\\r");break;case '\t':b.Append("\\t");break;case '"':b.Append("\\\"");break;
                    case '\\':b.Append("\\\\");break;case '\n':b.Append("\\n");break;case '\b':b.Append("\\b");break;case '\f':b.Append("\\f");break;
                    default:if(c<' '||c=='\''||c=='<'||c=='>'||c=='&'||c=='\u0085'||c=='\u2028'||c=='\u2029')b.Append("\\u").Append(((int)c).ToString("x4"));else b.Append(c);break;
                }
            }b.Append('"');
        }
    }
}
