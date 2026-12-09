package ledger

import (
	"bytes"
	"encoding/base64"
	"encoding/json"
	"time"
)

const MaxPayload = 4 << 20

type Record struct {
	Index     uint64   `json:"-"`
	Timestamp int64    `json:"-"`
	PrevHash  [32]byte `json:"-"`
	Payload   []byte   `json:"-"`
	Hash      [32]byte `json:"-"`
}
type recordJSON struct {
	Index     uint64 `json:"index"`
	Timestamp int64  `json:"timestamp"`
	PrevHash  string `json:"prev_hash"`
	Payload   string `json:"payload"`
	Hash      string `json:"hash"`
}

func (r Record) MarshalJSON() ([]byte, error) {
	return json.Marshal(recordJSON{r.Index, r.Timestamp, base64.StdEncoding.EncodeToString(r.PrevHash[:]), base64.StdEncoding.EncodeToString(r.Payload), base64.StdEncoding.EncodeToString(r.Hash[:])})
}
func (r *Record) UnmarshalJSON(b []byte) error {
	dec := json.NewDecoder(bytes.NewReader(b))
	dec.DisallowUnknownFields()
	var v recordJSON
	if err := dec.Decode(&v); err != nil {
		return err
	}
	prev, err := base64.StdEncoding.Strict().DecodeString(v.PrevHash)
	if err != nil || len(prev) != 32 {
		return ErrInvalid
	}
	hash, err := base64.StdEncoding.Strict().DecodeString(v.Hash)
	if err != nil || len(hash) != 32 {
		return ErrInvalid
	}
	payload, err := base64.StdEncoding.Strict().DecodeString(v.Payload)
	if err != nil || len(payload) > MaxPayload {
		return ErrInvalid
	}
	r.Index = v.Index
	r.Timestamp = v.Timestamp
	r.Payload = payload
	copy(r.PrevHash[:], prev)
	copy(r.Hash[:], hash)
	return nil
}

type Checkpoint struct {
	Size      uint64    `json:"size"`
	Root      string    `json:"root"`
	HeadHash  string    `json:"head_hash"`
	PublicKey string    `json:"public_key"`
	Signature string    `json:"signature"`
	SignedAt  time.Time `json:"signed_at"`
}
type Config struct {
	Version   int    `json:"version"`
	PublicKey string `json:"public_key"`
}
type Proof struct {
	Version    int        `json:"version"`
	Index      uint64     `json:"index"`
	HeadHash   string     `json:"head_hash"`
	Path       []string   `json:"path"`
	Checkpoint Checkpoint `json:"checkpoint"`
}
type ConsistencyProof struct {
	Version int        `json:"version"`
	Old     Checkpoint `json:"old"`
	New     Checkpoint `json:"new"`
	Path    []string   `json:"path"`
}
