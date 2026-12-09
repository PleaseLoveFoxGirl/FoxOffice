package ledger

import (
	"crypto/ed25519"
	"encoding/base64"
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
	"sync"
	"testing"
)

const testPass = "correct horse battery"

func chain(n int) []Record {
	out := make([]Record, n)
	prev := make([]byte, 32)
	for i := range out {
		out[i] = Record{Index: uint64(i), Timestamp: int64(i + 1), Payload: []byte(fmt.Sprintf("record-%d", i))}
		copy(out[i].PrevHash[:], prev)
		out[i].Hash = recordDigest(out[i].Index, out[i].Timestamp, prev, out[i].Payload)
		prev = out[i].Hash[:]
	}
	return out
}
func TestMerkleAllPositions(t *testing.T) {
	for n := 1; n <= 128; n++ {
		records := chain(n)
		root := Root(records)
		for i := 0; i < n; i++ {
			path, err := InclusionProof(records, i, n)
			if err != nil {
				t.Fatal(err)
			}
			if err = VerifyInclusion(records[i].Hash[:], i, n, root, path); err != nil {
				t.Fatalf("n=%d i=%d: %v", n, i, err)
			}
			bad := append([]byte(nil), root...)
			bad[0] ^= 1
			if VerifyInclusion(records[i].Hash[:], i, n, bad, path) == nil {
				t.Fatal("wrong root accepted")
			}
			if len(path) > 0 {
				short := path[:len(path)-1]
				if VerifyInclusion(records[i].Hash[:], i, n, root, short) == nil {
					t.Fatal("short path accepted")
				}
			}
		}
	}
}
func setupLedger(t *testing.T) (string, ed25519.PrivateKey, ed25519.PublicKey) {
	t.Helper()
	dir := t.TempDir()
	prefix := filepath.Join(dir, "key")
	if err := GenerateKeys(prefix, testPass); err != nil {
		t.Fatal(err)
	}
	priv, err := ReadPrivate(prefix+".sec", testPass)
	if err != nil {
		t.Fatal(err)
	}
	pub, err := ReadPublic(prefix + ".pub")
	if err != nil {
		t.Fatal(err)
	}
	logDir := filepath.Join(dir, "log")
	if err = Init(logDir, pub); err != nil {
		t.Fatal(err)
	}
	return logDir, priv, pub
}
func TestSignedLogProofsAndConsistency(t *testing.T) {
	dir, priv, pub := setupLedger(t)
	l, err := Load(dir)
	if err != nil {
		t.Fatal(err)
	}
	if _, err = Sign(l, priv); err != nil {
		t.Fatal(err)
	}
	if _, err = Verify(dir, pub); err != nil {
		t.Fatal(err)
	}
	oldPath := filepath.Join(t.TempDir(), "old.json")
	oldBytes, _ := json.Marshal(l.Checkpoint)
	if err = os.WriteFile(oldPath, oldBytes, 0600); err != nil {
		t.Fatal(err)
	}
	for i := 0; i < 19; i++ {
		if err = Append(l, priv, []byte(fmt.Sprintf("payload-%d", i))); err != nil {
			t.Fatal(err)
		}
		if i == 4 {
			oldBytes, _ = json.Marshal(l.Checkpoint)
			if err = os.WriteFile(oldPath, oldBytes, 0600); err != nil {
				t.Fatal(err)
			}
		}
	}
	verified, err := Verify(dir, pub)
	if err != nil {
		t.Fatal(err)
	}
	for i := 0; i < 19; i++ {
		p, err := MakeProof(dir, pub, uint64(i))
		if err != nil {
			t.Fatal(err)
		}
		if err = VerifyProof(p, pub); err != nil {
			t.Fatal(err)
		}
		p.Path[0] = base64.StdEncoding.EncodeToString(make([]byte, 32))
		if VerifyProof(p, pub) == nil {
			t.Fatal("tampered proof accepted")
		}
	}
	cp, err := MakeConsistency(dir, oldPath, pub)
	if err != nil {
		t.Fatal(err)
	}
	if err = VerifyConsistency(cp, pub); err != nil {
		t.Fatal(err)
	}
	cp.Path[0] = base64.StdEncoding.EncodeToString(make([]byte, 32))
	if VerifyConsistency(cp, pub) == nil {
		t.Fatal("tampered consistency proof accepted")
	}
	otherPub := make(ed25519.PublicKey, 32)
	if VerifyProof(Proof{}, otherPub) == nil {
		t.Fatal("empty proof accepted")
	}
	if verified.Checkpoint.Size != 19 {
		t.Fatal("wrong signed size")
	}
}
func TestUnsignedSuffixAndTampering(t *testing.T) {
	dir, priv, pub := setupLedger(t)
	l, _ := Load(dir)
	for i := 0; i < 3; i++ {
		if err := Append(l, priv, []byte{byte(i)}); err != nil {
			t.Fatal(err)
		}
	}
	cp2 := *l.Checkpoint
	cp2.Size = 2
	root := Root(l.Records[:2])
	cp2.Root = base64.StdEncoding.EncodeToString(root)
	cp2.HeadHash = base64.StdEncoding.EncodeToString(l.Records[1].Hash[:])
	cp2.Signature = base64.StdEncoding.EncodeToString(ed25519.Sign(priv, checkpointMessage(cp2.Size, root, l.Records[1].Hash[:])))
	b, _ := json.Marshal(cp2)
	if err := os.WriteFile(filepath.Join(dir, "checkpoint.json"), b, 0644); err != nil {
		t.Fatal(err)
	}
	verified, err := Verify(dir, pub)
	if err != nil || verified.Checkpoint.Size != 2 {
		t.Fatalf("valid unsigned suffix rejected: %v", err)
	}
	var r Record
	r = l.Records[0]
	r.Payload = []byte("changed")
	r.Hash = recordDigest(r.Index, r.Timestamp, r.PrevHash[:], r.Payload)
	bad, _ := json.Marshal(r)
	original, _ := os.ReadFile(filepath.Join(dir, "records.jsonl"))
	lines := string(original)
	for i := 0; i < len(lines); i++ {
		if lines[i] == '\n' {
			modified := append(bad, '\n')
			modified = append(modified, original[i+1:]...)
			if err = os.WriteFile(filepath.Join(dir, "records.jsonl"), modified, 0644); err != nil {
				t.Fatal(err)
			}
			break
		}
	}
	if _, err = Load(dir); err == nil {
		t.Fatal("modified chain accepted")
	}
}
func TestConcurrentWritersAndWrongPassword(t *testing.T) {
	dir, priv, pub := setupLedger(t)
	prefix := filepath.Join(filepath.Dir(dir), "key")
	if _, err := ReadPrivate(prefix+".sec", "wrong password"); err == nil {
		t.Fatal("wrong password accepted")
	}
	var wg sync.WaitGroup
	errs := make(chan error, 10)
	for i := 0; i < 10; i++ {
		wg.Add(1)
		go func(i int) {
			defer wg.Done()
			l, err := Load(dir)
			if err == nil {
				err = Append(l, priv, []byte(fmt.Sprintf("writer-%d", i)))
			}
			errs <- err
		}(i)
	}
	wg.Wait()
	close(errs)
	for err := range errs {
		if err != nil {
			t.Fatal(err)
		}
	}
	l, err := Verify(dir, pub)
	if err != nil || len(l.Records) != 10 {
		t.Fatalf("concurrent append: n=%d err=%v", len(l.Records), err)
	}
}
