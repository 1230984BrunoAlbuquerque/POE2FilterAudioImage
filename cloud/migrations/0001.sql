CREATE TABLE login(state TEXT PRIMARY KEY, challenge TEXT NOT NULL, expires INTEGER NOT NULL, code TEXT UNIQUE, uid TEXT, name TEXT);
CREATE TABLE sessions(token TEXT PRIMARY KEY, uid TEXT NOT NULL, name TEXT NOT NULL, expires INTEGER NOT NULL);
CREATE INDEX session_expiry ON sessions(expires);
CREATE TABLE profiles(id TEXT PRIMARY KEY, name TEXT NOT NULL, rev INTEGER NOT NULL DEFAULT 0, body TEXT NOT NULL DEFAULT '[]', author TEXT, updated INTEGER);
CREATE TABLE members(profile TEXT REFERENCES profiles(id), uid TEXT, name TEXT, role TEXT CHECK(role IN ('editor','subscriber')), PRIMARY KEY(profile,uid));
CREATE INDEX subscriptions ON members(uid);
CREATE TABLE invites(token TEXT PRIMARY KEY, profile TEXT REFERENCES profiles(id), role TEXT NOT NULL, expires INTEGER NOT NULL, uses INTEGER NOT NULL);
CREATE INDEX profile_invites ON invites(profile);
CREATE TABLE claims(token TEXT REFERENCES invites(token), uid TEXT, name TEXT, PRIMARY KEY(token,uid));
CREATE TRIGGER redeem AFTER INSERT ON claims BEGIN
  SELECT CASE WHEN NOT EXISTS(SELECT 1 FROM invites WHERE token=NEW.token AND uses>0 AND expires>unixepoch()) THEN RAISE(ABORT,'invalid invite') END;
  INSERT INTO members SELECT profile,NEW.uid,NEW.name,role FROM invites WHERE token=NEW.token;
  UPDATE invites SET uses=uses-1 WHERE token=NEW.token;
END;
CREATE TABLE chunks(profile TEXT REFERENCES profiles(id), hash TEXT, size INTEGER NOT NULL, status TEXT NOT NULL, touched INTEGER NOT NULL, PRIMARY KEY(profile,hash));
CREATE INDEX expiry ON chunks(status,touched);
CREATE TABLE history(profile TEXT, rev INTEGER, uid TEXT, request TEXT, created INTEGER, PRIMARY KEY(profile,rev), UNIQUE(profile,uid,request));
CREATE TRIGGER storage_cap BEFORE INSERT ON chunks
WHEN (SELECT coalesce(sum(size),0) FROM chunks)+NEW.size>800000000 OR (SELECT count(*) FROM chunks)>=10000
BEGIN SELECT RAISE(ABORT,'capacity'); END;
CREATE TRIGGER promote AFTER UPDATE OF rev ON profiles BEGIN
  SELECT CASE WHEN EXISTS(
    SELECT 1 FROM json_each(NEW.body) a, json_each(a.value,'$.parts') part
    LEFT JOIN chunks c ON c.profile=NEW.id AND c.hash=part.value
    WHERE c.status IS NULL OR c.status NOT IN ('ready','live')
       OR c.size!=min(4194304,json_extract(a.value,'$.size')-4194304*part.key)
  ) THEN RAISE(ABORT,'missing chunk') END;
  UPDATE chunks SET status='ready',touched=unixepoch() WHERE profile=NEW.id AND status='live';
  UPDATE chunks SET status='live' WHERE profile=NEW.id AND hash IN
    (SELECT part.value FROM json_each(NEW.body) a,json_each(a.value,'$.parts') part);
END;
ALTER TABLE profiles ADD COLUMN request TEXT;
CREATE TRIGGER revision_log AFTER UPDATE OF rev ON profiles BEGIN
 INSERT INTO history VALUES(NEW.id,NEW.rev,NEW.author,NEW.request,unixepoch());
END;
