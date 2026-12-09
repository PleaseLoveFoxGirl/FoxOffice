package ledger

import (
	"crypto/sha256"
	"encoding/binary"
	"errors"
	"fmt"
)

var ErrInvalid = errors.New("invalid ledger data")

func leafHash(recordHash []byte) []byte {
	h := sha256.New()
	h.Write([]byte{0})
	h.Write(recordHash)
	return h.Sum(nil)
}
func nodeHash(left, right []byte) []byte {
	h := sha256.New()
	h.Write([]byte{1})
	h.Write(left)
	h.Write(right)
	return h.Sum(nil)
}
func largestPowerBelow(n int) int {
	k := 1
	for k <= (n-1)/2 {
		k <<= 1
	}
	return k
}

func Root(records []Record) []byte {
	if len(records) == 0 {
		sum := sha256.Sum256([]byte("FOXLEDGER-EMPTY-v1\x00"))
		return sum[:]
	}
	return rootAt(records, 0, len(records))
}
func rootAt(records []Record, start, n int) []byte {
	if n == 1 {
		return leafHash(records[start].Hash[:])
	}
	k := largestPowerBelow(n)
	return nodeHash(rootAt(records, start, k), rootAt(records, start+k, n-k))
}

func InclusionProof(records []Record, index, size int) ([][]byte, error) {
	if size < 1 || size > len(records) || index < 0 || index >= size {
		return nil, ErrInvalid
	}
	return proveAt(records, 0, index, size), nil
}
func proveAt(records []Record, start, index, n int) [][]byte {
	if n == 1 {
		return nil
	}
	k := largestPowerBelow(n)
	if index < k {
		p := proveAt(records, start, index, k)
		return append(p, rootAt(records, start+k, n-k))
	}
	p := proveAt(records, start+k, index-k, n-k)
	return append(p, rootAt(records, start, k))
}

func VerifyInclusion(recordHash []byte, index, size int, root []byte, path [][]byte) error {
	if len(recordHash) != 32 || len(root) != 32 || index < 0 || size < 1 || index >= size {
		return ErrInvalid
	}
	used := 0
	got, err := verifyAt(recordHash, index, size, path, &used)
	if err != nil || used != len(path) || !equal(got, root) {
		return errors.New("inclusion proof mismatch")
	}
	return nil
}
func verifyAt(hash []byte, index, n int, path [][]byte, used *int) ([]byte, error) {
	if n == 1 {
		return leafHash(hash), nil
	}
	if *used >= len(path) {
		return nil, ErrInvalid
	}
	sibling := path[len(path)-1-*used]
	*used = *used + 1
	if len(sibling) != 32 {
		return nil, ErrInvalid
	}
	k := largestPowerBelow(n)
	if index < k {
		left, err := verifyAt(hash, index, k, path, used)
		if err != nil {
			return nil, err
		}
		return nodeHash(left, sibling), nil
	}
	right, err := verifyAt(hash, index-k, n-k, path, used)
	if err != nil {
		return nil, err
	}
	return nodeHash(sibling, right), nil
}

func recordDigest(index uint64, unix int64, previous []byte, payload []byte) [32]byte {
	h := sha256.New()
	h.Write([]byte("FOXLEDGER-RECORD-v1\x00"))
	var b [8]byte
	binary.BigEndian.PutUint64(b[:], index)
	h.Write(b[:])
	binary.BigEndian.PutUint64(b[:], uint64(unix))
	h.Write(b[:])
	h.Write(previous)
	binary.BigEndian.PutUint64(b[:], uint64(len(payload)))
	h.Write(b[:])
	h.Write(payload)
	var out [32]byte
	copy(out[:], h.Sum(nil))
	return out
}
func checkpointMessage(size uint64, root, head []byte) []byte {
	b := make([]byte, 8+32+32)
	binary.BigEndian.PutUint64(b, size)
	copy(b[8:], root)
	copy(b[40:], head)
	return append([]byte("FOXLEDGER-CHECKPOINT-v1\x00"), b...)
}
func equal(a, b []byte) bool {
	if len(a) != len(b) {
		return false
	}
	var v byte
	for i := range a {
		v |= a[i] ^ b[i]
	}
	return v == 0
}
func validateRecord(r Record, expected uint64, previous []byte) error {
	if r.Index != expected || len(r.Payload) > MaxPayload || !equal(r.PrevHash[:], previous) {
		return fmt.Errorf("%w at record %d", ErrInvalid, expected)
	}
	digest := recordDigest(r.Index, r.Timestamp, previous, r.Payload)
	if !equal(digest[:], r.Hash[:]) {
		return fmt.Errorf("record hash mismatch at %d", expected)
	}
	return nil
}
