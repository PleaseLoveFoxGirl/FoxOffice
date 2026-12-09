package ledger

import (
	"crypto/ed25519"
	"encoding/base64"
	"errors"
)

func MakeProof(dir string, trusted ed25519.PublicKey, index uint64) (Proof, error) {
	l, err := Verify(dir, trusted)
	if err != nil {
		return Proof{}, err
	}
	cp := *l.Checkpoint
	if index >= cp.Size {
		return Proof{}, errors.New("index is outside signed checkpoint")
	}
	path, err := InclusionProof(l.Records, int(index), int(cp.Size))
	if err != nil {
		return Proof{}, err
	}
	strings := make([]string, len(path))
	for i := range path {
		strings[i] = base64.StdEncoding.EncodeToString(path[i])
	}
	return Proof{Version: 1, Index: index, HeadHash: base64.StdEncoding.EncodeToString(l.Records[index].Hash[:]), Path: strings, Checkpoint: cp}, nil
}
func decodePath(in []string) ([][]byte, error) {
	if len(in) > 64 {
		return nil, ErrInvalid
	}
	out := make([][]byte, len(in))
	for i, s := range in {
		b, err := base64.StdEncoding.Strict().DecodeString(s)
		if err != nil || len(b) != 32 {
			return nil, ErrInvalid
		}
		out[i] = b
	}
	return out, nil
}
func VerifyProof(p Proof, trusted ed25519.PublicKey) error {
	if p.Version != 1 {
		return ErrInvalid
	}
	root, _, err := VerifyCheckpoint(p.Checkpoint, trusted)
	if err != nil {
		return err
	}
	if p.Checkpoint.Size > uint64(^uint(0)>>1) || p.Index >= p.Checkpoint.Size {
		return ErrInvalid
	}
	head, err := base64.StdEncoding.Strict().DecodeString(p.HeadHash)
	if err != nil || len(head) != 32 {
		return ErrInvalid
	}
	path, err := decodePath(p.Path)
	if err != nil {
		return err
	}
	return VerifyInclusion(head, int(p.Index), int(p.Checkpoint.Size), root, path)
}
func MakeConsistency(dir, oldPath string, trusted ed25519.PublicKey) (ConsistencyProof, error) {
	l, err := Verify(dir, trusted)
	if err != nil {
		return ConsistencyProof{}, err
	}
	var old Checkpoint
	if err = strictJSON(oldPath, 1<<20, &old); err != nil {
		return ConsistencyProof{}, err
	}
	if _, _, err = VerifyCheckpoint(old, trusted); err != nil {
		return ConsistencyProof{}, err
	}
	cp := ConsistencyProof{Version: 1, Old: old, New: *l.Checkpoint}
	if old.Size == 0 || old.Size == cp.New.Size {
		return cp, nil
	}
	if old.Size > cp.New.Size {
		return cp, errors.New("old checkpoint is newer")
	}
	path, err := InclusionProof(l.Records, int(old.Size-1), int(cp.New.Size))
	if err != nil {
		return cp, err
	}
	cp.Path = make([]string, len(path))
	for i := range path {
		cp.Path[i] = base64.StdEncoding.EncodeToString(path[i])
	}
	return cp, nil
}
func VerifyConsistency(p ConsistencyProof, trusted ed25519.PublicKey) error {
	if p.Version != 1 || p.Old.Size > p.New.Size {
		return ErrInvalid
	}
	oldRoot, oldHead, err := VerifyCheckpoint(p.Old, trusted)
	if err != nil {
		return err
	}
	newRoot, newHead, err := VerifyCheckpoint(p.New, trusted)
	if err != nil {
		return err
	}
	if p.Old.Size == p.New.Size {
		if !equal(oldRoot, newRoot) || !equal(oldHead, newHead) {
			return errors.New("same-size checkpoints differ")
		}
		return nil
	}
	if p.Old.Size == 0 {
		return nil
	}
	if p.New.Size > uint64(^uint(0)>>1) {
		return ErrInvalid
	}
	path, err := decodePath(p.Path)
	if err != nil {
		return err
	}
	return VerifyInclusion(oldHead, int(p.Old.Size-1), int(p.New.Size), newRoot, path)
}
