package ledger

import (
	"bufio"
	"crypto/ed25519"
	"encoding/base64"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"time"
)

type Log struct {
	Dir        string
	Config     Config
	Records    []Record
	Checkpoint *Checkpoint
}

func strictJSON(path string, max int64, dst any) error {
	f, err := os.Open(path)
	if err != nil {
		return err
	}
	defer f.Close()
	st, err := f.Stat()
	if err != nil || !st.Mode().IsRegular() || st.Size() > max {
		return ErrInvalid
	}
	dec := json.NewDecoder(io.LimitReader(f, max+1))
	dec.DisallowUnknownFields()
	if err = dec.Decode(dst); err != nil {
		return err
	}
	if dec.Decode(&struct{}{}) != io.EOF {
		return ErrInvalid
	}
	return nil
}
func writeAtomic(path string, b []byte, perm os.FileMode, replace bool) error {
	dir := filepath.Dir(path)
	f, err := os.CreateTemp(dir, ".foxledger-tmp-*")
	if err != nil {
		return err
	}
	tmp := f.Name()
	ok := false
	defer func() {
		f.Close()
		if !ok {
			os.Remove(tmp)
		}
	}()
	if err = f.Chmod(perm); err != nil {
		return err
	}
	if _, err = f.Write(b); err != nil {
		return err
	}
	if err = f.Sync(); err != nil {
		return err
	}
	if err = f.Close(); err != nil {
		return err
	}
	if err = publishFile(tmp, path, replace); err != nil {
		return err
	}
	ok = true
	return nil
}

func LoadProof(path string, dst any) error { return strictJSON(path, 4<<20, dst) }
func Init(dir string, public ed25519.PublicKey) error {
	if len(public) != ed25519.PublicKeySize {
		return ErrInvalid
	}
	if err := os.MkdirAll(dir, 0700); err != nil {
		return err
	}
	cfg := Config{Version: 1, PublicKey: base64.StdEncoding.EncodeToString(public)}
	b, _ := json.Marshal(cfg)
	if err := writeAtomic(filepath.Join(dir, "config.json"), append(b, '\n'), 0644, false); err != nil {
		return err
	}
	f, err := os.OpenFile(filepath.Join(dir, "records.jsonl"), os.O_CREATE|os.O_EXCL|os.O_WRONLY, 0644)
	if err != nil {
		return err
	}
	return f.Close()
}
func Load(dir string) (*Log, error) {
	l := &Log{Dir: dir}
	if err := strictJSON(filepath.Join(dir, "config.json"), 4096, &l.Config); err != nil {
		return nil, err
	}
	if l.Config.Version != 1 {
		return nil, ErrInvalid
	}
	pub, err := base64.StdEncoding.Strict().DecodeString(l.Config.PublicKey)
	if err != nil || len(pub) != ed25519.PublicKeySize {
		return nil, ErrInvalid
	}
	f, err := os.Open(filepath.Join(dir, "records.jsonl"))
	if err != nil {
		return nil, err
	}
	defer f.Close()
	scan := bufio.NewScanner(f)
	scan.Buffer(make([]byte, 65536), MaxPayload*2+65536)
	previous := make([]byte, 32)
	for scan.Scan() {
		line := scan.Bytes()
		if len(line) == 0 {
			return nil, ErrInvalid
		}
		var r Record
		if json.Unmarshal(line, &r) != nil || validateRecord(r, uint64(len(l.Records)), previous) != nil {
			return nil, fmt.Errorf("%w: invalid record chain", ErrInvalid)
		}
		l.Records = append(l.Records, r)
		previous = r.Hash[:]
	}
	if err = scan.Err(); err != nil {
		return nil, err
	}
	var cp Checkpoint
	if err = strictJSON(filepath.Join(dir, "checkpoint.json"), 1<<20, &cp); err == nil {
		l.Checkpoint = &cp
	} else if !errors.Is(err, os.ErrNotExist) {
		return nil, err
	}
	return l, nil
}
func (l *Log) public() (ed25519.PublicKey, error) {
	b, err := base64.StdEncoding.Strict().DecodeString(l.Config.PublicKey)
	if err != nil || len(b) != ed25519.PublicKeySize {
		return nil, ErrInvalid
	}
	return ed25519.PublicKey(b), nil
}
func Sign(l *Log, private ed25519.PrivateKey) (Checkpoint, error) {
	if len(private) != ed25519.PrivateKeySize {
		return Checkpoint{}, ErrInvalid
	}
	pub := private.Public().(ed25519.PublicKey)
	expected, _ := l.public()
	if !pub.Equal(expected) {
		return Checkpoint{}, errors.New("private key does not match ledger")
	}
	n := len(l.Records)
	root := Root(l.Records)
	head := make([]byte, 32)
	if n != 0 {
		head = l.Records[n-1].Hash[:]
	}
	cp := Checkpoint{Size: uint64(n), Root: base64.StdEncoding.EncodeToString(root), HeadHash: base64.StdEncoding.EncodeToString(head), PublicKey: base64.StdEncoding.EncodeToString(pub), SignedAt: time.Now().UTC()}
	cp.Signature = base64.StdEncoding.EncodeToString(ed25519.Sign(private, checkpointMessage(cp.Size, root, head)))
	b, err := json.Marshal(cp)
	if err != nil {
		return cp, err
	}
	if err = writeAtomic(filepath.Join(l.Dir, "checkpoint.json"), append(b, '\n'), 0644, true); err != nil {
		return cp, err
	}
	l.Checkpoint = &cp
	return cp, nil
}
func Append(l *Log, private ed25519.PrivateKey, payload []byte) error {
	if len(payload) > MaxPayload {
		return errors.New("payload exceeds 4 MiB limit")
	}
	lock, err := os.OpenFile(filepath.Join(l.Dir, "lock"), os.O_CREATE|os.O_RDWR, 0600)
	if err != nil {
		return err
	}
	defer lock.Close()
	if err = lockFile(lock); err != nil {
		return errors.New("cannot lock ledger")
	}
	defer func() { _ = unlockFile(lock) }()
	fresh, err := Load(l.Dir)
	if err != nil {
		return err
	}
	previous := make([]byte, 32)
	if len(fresh.Records) != 0 {
		previous = fresh.Records[len(fresh.Records)-1].Hash[:]
	}
	r := Record{Index: uint64(len(fresh.Records)), Timestamp: time.Now().Unix(), Payload: append([]byte(nil), payload...)}
	copy(r.PrevHash[:], previous)
	r.Hash = recordDigest(r.Index, r.Timestamp, previous, r.Payload)
	b, _ := json.Marshal(r)
	f, err := os.OpenFile(filepath.Join(l.Dir, "records.jsonl"), os.O_WRONLY|os.O_APPEND, 0)
	if err != nil {
		return err
	}
	if _, err = f.Write(append(b, '\n')); err == nil {
		err = f.Sync()
	}
	closeErr := f.Close()
	if err != nil {
		return err
	}
	if closeErr != nil {
		return closeErr
	}
	fresh.Records = append(fresh.Records, r)
	*l = *fresh
	_, err = Sign(l, private)
	return err
}
func VerifyCheckpoint(cp Checkpoint, trusted ed25519.PublicKey) ([]byte, []byte, error) {
	if len(trusted) != ed25519.PublicKeySize {
		return nil, nil, ErrInvalid
	}
	pub, err := base64.StdEncoding.Strict().DecodeString(cp.PublicKey)
	if err != nil || !trusted.Equal(ed25519.PublicKey(pub)) {
		return nil, nil, errors.New("checkpoint key is not trusted")
	}
	root, err := base64.StdEncoding.Strict().DecodeString(cp.Root)
	if err != nil || len(root) != 32 {
		return nil, nil, ErrInvalid
	}
	head, err := base64.StdEncoding.Strict().DecodeString(cp.HeadHash)
	if err != nil || len(head) != 32 {
		return nil, nil, ErrInvalid
	}
	sig, err := base64.StdEncoding.Strict().DecodeString(cp.Signature)
	if err != nil || len(sig) != ed25519.SignatureSize || !ed25519.Verify(trusted, checkpointMessage(cp.Size, root, head), sig) {
		return nil, nil, errors.New("invalid checkpoint signature")
	}
	if cp.Size == 0 {
		empty := Root(nil)
		for _, v := range head {
			if v != 0 {
				return nil, nil, ErrInvalid
			}
		}
		if !equal(root, empty) {
			return nil, nil, ErrInvalid
		}
	}
	return root, head, nil
}
func Verify(dir string, trusted ed25519.PublicKey) (*Log, error) {
	l, err := Load(dir)
	if err != nil {
		return nil, err
	}
	if l.Checkpoint == nil {
		return nil, errors.New("no signed checkpoint")
	}
	root, head, err := VerifyCheckpoint(*l.Checkpoint, trusted)
	if err != nil {
		return nil, err
	}
	cp := l.Checkpoint
	if cp.Size > uint64(len(l.Records)) {
		return nil, errors.New("checkpoint is ahead of records")
	}
	expectedRoot := Root(l.Records[:cp.Size])
	if !equal(root, expectedRoot) {
		return nil, errors.New("checkpoint root mismatch")
	}
	if cp.Size == 0 {
		for _, v := range head {
			if v != 0 {
				return nil, ErrInvalid
			}
		}
	} else if !equal(head, l.Records[cp.Size-1].Hash[:]) {
		return nil, errors.New("checkpoint head mismatch")
	}
	return l, nil
}
