using System;
using System.IO;
using System.IO.Compression;

public sealed class Wire {
    public const uint Channel=0x53573241;
    public const byte Request=1, Plan=2, World=3, Ack=4, Resume=5, Abort=6;
    const int Limit=96*1024*1024;
    public int session, frame;
    public Guid token;
    public byte kind;
    public uint checksum;
    public byte[] payload;
    public byte[] Pack(int offset) {
        using(var ms=new MemoryStream()){
            var w=new BinaryWriter(ms);
            w.Write(new byte[offset]);
            w.Write(Channel); w.Write(kind); w.Write(session); w.Write(token.ToByteArray());
            w.Write(frame); w.Write(checksum);
            if(kind==World){
                if(payload.Length<16 || payload.Length>Limit) throw new InvalidDataException();
                w.Write(payload.Length);
                using(var hash=System.Security.Cryptography.SHA256.Create())w.Write(hash.ComputeHash(payload));
                using(var z=new GZipStream(ms,CompressionMode.Compress,true))z.Write(payload,0,payload.Length);
            }
            return ms.ToArray();
        }
    }
    public static Wire Parse(byte[] data,int offset,int size, Guid expected,bool host,int sessionId) {
        if(offset<0 || size>data.Length || size-offset<33 || size>Limit+1048576)throw new InvalidDataException();
        using(var ms=new MemoryStream(data,offset,size-offset,false)){
            var r=new BinaryReader(ms);
            if(r.ReadUInt32()!=Channel)throw new InvalidDataException();
            var p=new Wire{kind=r.ReadByte(),session=r.ReadInt32(),token=new Guid(r.ReadBytes(16)),frame=r.ReadInt32(),checksum=r.ReadUInt32()};
            if(p.session!=sessionId || p.token==Guid.Empty || p.frame<0 || p.kind<Request || p.kind>Abort)return null;
            if(p.kind==Request ? !host || expected!=Guid.Empty : expected!=p.token)return null;
            if(p.kind==World){
                if(host)return null;
                int n=r.ReadInt32();
                if(n<16 || n>Limit)throw new InvalidDataException();
                byte[] expectedHash=r.ReadBytes(32);
                p.payload=new byte[n];
                using(var z=new GZipStream(ms,CompressionMode.Decompress)){
                    for(int i=0;i<n;){
                        int count=z.Read(p.payload,i,n-i);
                        if(count==0)throw new EndOfStreamException();
                        i+=count;
                    }
                    if(z.ReadByte()!=-1)throw new InvalidDataException();
                    using(var hash=System.Security.Cryptography.SHA256.Create()){
                        if(!System.Linq.Enumerable.SequenceEqual(expectedHash,hash.ComputeHash(p.payload)))throw new InvalidDataException("Damaged snapshot");
                    }
                }
            }else if(ms.Position!=ms.Length)throw new InvalidDataException();
            return p;
        }
    }
}
public sealed class Exchange {
    public readonly bool host;
    public readonly Guid token;
    public readonly float deadline;
    public int target=-1;
    public byte phase;
    public uint checksum;
    public byte[] pending;
    public Exchange(bool server,Guid id,float now){
        host=server; token=id; deadline=now+25; phase=Wire.Request;
    }
    public void Schedule(int local,int remote){
        if(!host || phase!=Wire.Request || local<0 || remote<0 || Math.Abs((long)local-remote)>180)throw new InvalidDataException();
        target=checked(Math.Max(local,remote)+30); phase=Wire.Plan;
    }
    public bool Accept(Wire p,int here){
        if(p==null || p.token!=token)return false;
        if(p.kind==Wire.Abort){phase=Wire.Abort;return true;}
        if(!host && phase==Wire.Request && p.kind==Wire.Plan && p.frame>here && (long)p.frame-here<=240){
            target=p.frame;phase=Wire.Plan;return true;
        }
        if(p.frame!=target)return false;
        if(!host && phase==Wire.Plan && p.kind==Wire.World && p.payload!=null){
            pending=p.payload;checksum=p.checksum;phase=Wire.World;return true;
        }
        if(here!=target || checksum!=p.checksum)return false;
        if((host && phase==Wire.World && p.kind==Wire.Ack) || (!host && phase==Wire.Ack && p.kind==Wire.Resume)){
            phase=Wire.Resume;return true;
        }
        return false;
    }
    public bool Frozen(int here){return target>=0 && here>=target && phase!=Wire.Resume && phase!=Wire.Abort;}
    public bool Expired(float now,int here){return now>=deadline || (target>=0 && here>target);}
}


public sealed class Pairing {
    public const byte Offer=7, Reply=8, Confirm=9, Revoke=10;
    public const uint Version=0x000203;
    public Guid id=Guid.Empty;
    public bool active;
    int attempts;
    float next;
    public bool Probe(float now){
        if(active || now<next || attempts>=4)return false;
        if(id==Guid.Empty)id=Guid.NewGuid();
        next=now+3;attempts++;return true;
    }
    public Wire Message(byte kind,int session){
        return new Wire{kind=kind,session=session,token=id,frame=0,checksum=Version};
    }
    public byte Receive(bool host,byte[] data,int offset,int size,int session){
        if(offset<0 || size>data.Length || size-offset!=33)return 0;
        using(var r=new BinaryReader(new MemoryStream(data,offset,33,false))){
            if(r.ReadUInt32()!=Wire.Channel)return 0;
            byte k=r.ReadByte();
            if(r.ReadInt32()!=session)return 0;
            Guid other=new Guid(r.ReadBytes(16));
            if(other==Guid.Empty || r.ReadInt32()!=0 || r.ReadUInt32()!=Version)return 0;
            if(!host && k==Offer){
                if(id!=other)active=false;
                id=other;return Reply;
            }
            if(other!=id)return 0;
            if(host && k==Reply)return Confirm;
            if(!host && k==Confirm)active=true;
            if(!host && k==Revoke){active=false;id=Guid.Empty;}
            return 0;
        }
    }
}

// The comparison consumes its queue entry. Retain the failure across Unity
// updates until the reliable pairing confirmation arrives or the wait expires.
public sealed class JoinMismatch {
    public enum Action { Wait, Recover, Report }
    public bool Pending { get; private set; }
    float until;
    public Action Decide(float now,bool confirmed,bool ready,bool eligible){
        if(!eligible || (Pending && now>=until)){
            Pending=false;return Action.Report;
        }
        if(confirmed && ready){Pending=false;return Action.Recover;}
        if(!Pending){Pending=true;until=now+5;}
        return Action.Wait;
    }
}

