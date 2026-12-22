using System;
using System.IO;
using System.Linq;
class SyncTest {
 static void Check(bool b){if(!b)throw new Exception("assertion");}
 static Wire Deliver(Wire w,bool toHost,Guid id){
  byte[] data=w.Pack(12);
  return Wire.Parse(data,12,data.Length,id,toHost,72);
 }
 static byte Pair(Pairing receiver,bool host,Wire p){
  byte[] bytes=p.Pack(12);
  return receiver.Receive(host,bytes,12,bytes.Length,72);
 }
 static void Main(){
  var m=new JoinMismatch();
  Check(m.Decide(10,false,false,true)==JoinMismatch.Action.Wait && m.Pending);
  Check(m.Decide(10.1f,true,false,true)==JoinMismatch.Action.Wait);
  Check(m.Decide(10.2f,true,true,true)==JoinMismatch.Action.Recover && !m.Pending);
  Check(m.Decide(20,false,false,true)==JoinMismatch.Action.Wait);
  Check(m.Decide(24.9f,false,false,true)==JoinMismatch.Action.Wait);
  Check(m.Decide(25,false,false,true)==JoinMismatch.Action.Report && !m.Pending);
  Check(m.Decide(30,true,true,false)==JoinMismatch.Action.Report);
  Check(m.Decide(40,true,true,true)==JoinMismatch.Action.Recover);
  Console.WriteLine("PASS mismatch before confirmation, delayed readiness, timeout, cooldown, paired recovery");
  var silent=new Pairing();
  Check(silent.Probe(0) && !silent.Probe(1) && silent.Probe(3) && silent.Probe(6) && silent.Probe(9));
  Check(!silent.Probe(20) && !silent.active);
  var server=new Pairing();
  var guest=new Pairing();
  Check(server.Probe(0));
  var offer=server.Message(Pairing.Offer,72);
  offer.checksum++;
  Check(Pair(guest,false,offer)==0 && !guest.active);
  offer.checksum--;
  Check(Pair(guest,false,server.Message(Pairing.Offer,73))==0);
  Check(Pair(guest,false,offer)==Pairing.Reply && !guest.active);
  Check(Pair(server,true,silent.Message(Pairing.Reply,72))==0);
  Check(Pair(server,true,guest.Message(Pairing.Reply,72))==Pairing.Confirm);
  var confirm=server.Message(Pairing.Confirm,72);
  server.active=true;
  Check(Pair(guest,false,confirm)==0 && guest.active && !server.Probe(5));
  Check(Pair(guest,false,server.Message(Pairing.Revoke,72))==0 && !guest.active);
  Check(Pair(guest,false,confirm)==0 && !guest.active);
  var next=new Pairing();
  Check(next.Probe(0) && Pair(guest,false,next.Message(Pairing.Offer,72))==Pairing.Reply);
  Check(Pair(guest,false,confirm)==0 && !guest.active);
  Check(Pair(next,true,guest.Message(Pairing.Reply,72))==Pairing.Confirm);
  Check(Pair(guest,false,next.Message(Pairing.Confirm,72))==0 && guest.active);
  Console.WriteLine("PASS compatible pairing, unanswered probes, version/session mismatch, revoke, replay and reconnect");
  foreach(int skew in new[]{-12,0,13}){
   Guid id=Guid.NewGuid();
   var h=new Exchange(true,id,1);
   var c=new Exchange(false,id,0);
   var msg=new Wire{kind=Wire.Request,token=id,session=72,frame=500+skew};
   var req=Deliver(msg,true,Guid.Empty);
   Check(req!=null && Deliver(msg,true,id)==null);
   h.Schedule(500,req.frame);
   msg.kind=Wire.Plan; msg.frame=h.target;
   Check(Deliver(msg,false,Guid.NewGuid())==null);
   Check(c.Accept(Deliver(msg,false,id),500+skew));
   Check(!c.Frozen(c.target-1) && c.Frozen(c.target) && h.Frozen(h.target));
   Check(!h.Expired(25,h.target) && h.Expired(26,h.target));
   Check(c.Expired(3,c.target+1));
   byte[] raw=new byte[skew==0?24288221:40000];new Random(10).NextBytes(raw);
   msg.kind=Wire.World;msg.payload=raw;msg.checksum=h.checksum=1789;
   h.phase=Wire.World;
   byte[] broken=msg.Pack(12);
   broken[12+37]^=1;
   try{Wire.Parse(broken,12,broken.Length,id,false,72);throw new Exception("corruption accepted");}catch(InvalidDataException){}
   Check(Wire.Parse(broken,12,broken.Length,id,false,73)==null);
   Check(Deliver(msg,true,id)==null);
   Check(c.Accept(Deliver(msg,false,id),c.target-1) && c.pending.SequenceEqual(raw));
   Check(!c.Accept(msg,c.target));
   c.phase=Wire.Ack;msg.kind=Wire.Ack;msg.checksum++;
   Check(!h.Accept(Deliver(msg,true,id),h.target));
   msg.checksum--;
   Check(h.Accept(Deliver(msg,true,id),h.target));
   msg.kind=Wire.Resume;
   Check(!c.Accept(Deliver(msg,false,id),c.target-1));
   Check(c.Accept(Deliver(msg,false,id),c.target));
   Check(!c.Frozen(c.target) && !h.Frozen(h.target));
   Console.WriteLine("PASS host/guest protocol, skew {0}, {1} bytes",skew,raw.Length);
  }
  var a=new Exchange(false,Guid.NewGuid(),0);
  Check(a.Accept(new Wire{kind=Wire.Abort,token=a.token},1));
  Check(!a.Frozen(1));
  Console.WriteLine("PASS abort");
 }
}


