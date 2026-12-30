using Microsoft.Data.Sqlite;
namespace Meter;
public sealed class Ledger:IDisposable
{
    readonly SqliteConnection db;
    readonly Dictionary<Bucket,long> totals=[];
    readonly HashSet<Bucket> dirty=[];
    public long Received,Sent;
    public string Since {get;}
    static Ledger()=>SQLitePCL.Batteries_V2.Init();
    public Ledger(string path)
    {
        db=new(new SqliteConnectionStringBuilder{DataSource=path,Pooling=false,DefaultTimeout=2}.ToString());
        db.Open();
        Execute(@"CREATE TABLE IF NOT EXISTS traffic(day INTEGER,kind INTEGER,sent INTEGER,bytes INTEGER NOT NULL,PRIMARY KEY(day,kind,sent));
        CREATE TABLE IF NOT EXISTS alerts(month INTEGER, threshold INTEGER,PRIMARY KEY(month,threshold));
        CREATE TABLE IF NOT EXISTS info(id INTEGER PRIMARY KEY,started TEXT);
        ");
        using var c=db.CreateCommand();
        c.CommandText="INSERT OR IGNORE INTO info VALUES(1,$now)";c.Parameters.AddWithValue("$now",DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));c.ExecuteNonQuery();c.Parameters.Clear();
        c.CommandText="SELECT started FROM info WHERE id=1";
        Since=(string)c.ExecuteScalar()!;
        c.CommandText="SELECT * FROM traffic";
        using var r=c.ExecuteReader();
        while(r.Read()) totals[new(DateOnly.FromDayNumber(r.GetInt32(0)),(Kind)r.GetInt32(1),r.GetBoolean(2))]=r.GetInt64(3);
    }
    void Execute(string sql){using var c=db.CreateCommand();c.CommandText=sql;c.ExecuteNonQuery();}
    public void Add(Bucket key,long bytes){
        lock(totals){
            totals[key]=totals.GetValueOrDefault(key)+bytes;dirty.Add(key);
            if(key.Sent)Sent+=bytes;else Received+=bytes;
        }
    }
    public long[] Sum(DateOnly start,DateOnly end){
        long[] result=new long[8];
        lock(totals)foreach(var (k,v) in totals)if(k.Day>=start && k.Day<=end){
            int d=k.Sent?1:0;result[(int)k.Group*2+d]+=v;result[6+d]+=v;
        }
        return result;
    }
    public SortedDictionary<DateOnly,long[]> Daily(DateOnly from, DateOnly to){
        SortedDictionary<DateOnly,long[]> days=new();
        lock(totals)foreach(var (k,v) in totals)if(k.Day>=from && k.Day<=to){
            if(!days.TryGetValue(k.Day,out var row))days[k.Day]=row=new long[3];
            row[k.Sent?1:0]+=v;if(k.Group==Kind.Foreign)row[2]+=v;
        }
        return days;
    }
    public bool NotifyOnce(DateOnly day, int threshold,Quota q){
        if(q.Percent<threshold)return false;
        lock(db){
            using var c=db.CreateCommand();
            c.CommandText="INSERT OR IGNORE INTO alerts VALUES($m,$t)";
            c.Parameters.AddWithValue("$m",Quota.Month(day).DayNumber);c.Parameters.AddWithValue("$t",threshold);
            return c.ExecuteNonQuery()>0;
        }
    }
    public void Flush(){
        lock(db){
            Dictionary<Bucket,long> snapshot;
            lock(totals){
                if(dirty.Count==0)return;
                snapshot=dirty.ToDictionary(k=>k,k=>totals[k]);
            }
            using var tx=db.BeginTransaction();
            foreach(var (k,v) in snapshot){
                using var c=db.CreateCommand();c.Transaction=tx;
                c.CommandText="INSERT OR REPLACE INTO traffic VALUES($day,$kind,$sent,$bytes)";
                c.Parameters.AddWithValue("$day",k.Day.DayNumber);c.Parameters.AddWithValue("$kind",(int)k.Group);
                c.Parameters.AddWithValue("$sent",k.Sent);c.Parameters.AddWithValue("$bytes",v);
                c.ExecuteNonQuery();
            }
            tx.Commit();
            lock(totals)foreach(var (k,v) in snapshot)if(totals[k]==v)dirty.Remove(k);
        }
    }
    public void Dispose(){try{Flush();}finally{db.Dispose();}}
}
