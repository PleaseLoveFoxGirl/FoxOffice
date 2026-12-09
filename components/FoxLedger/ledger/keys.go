package ledger

import (
	"crypto/aes"
	"crypto/cipher"
	"crypto/ed25519"
	"crypto/rand"
	"encoding/base64"
	"encoding/json"
	"errors"
	"os"
	"path/filepath"

	"golang.org/x/crypto/scrypt"
)

type PublicFile struct {
	Version   int    `json:"version"`
	PublicKey string `json:"public_key"`
}
type privateFile struct {
	Version    int    `json:"version"`
	N          int    `json:"n"`
	R          int    `json:"r"`
	P          int    `json:"p"`
	Salt       string `json:"salt"`
	Nonce      string `json:"nonce"`
	Ciphertext string `json:"ciphertext"`
}

func GenerateKeys(prefix, passphrase string) error {
	if len(passphrase) < 12 || len(passphrase) > 1024 {
		return errors.New("passphrase must be 12-1024 bytes")
	}
	pub, priv, err := ed25519.GenerateKey(rand.Reader)
	if err != nil {
		return err
	}
	defer clear(priv)
	salt := make([]byte, 16)
	nonce := make([]byte, 12)
	if _, err = rand.Read(salt); err != nil {
		return err
	}
	if _, err = rand.Read(nonce); err != nil {
		return err
	}
	key, err := scrypt.Key([]byte(passphrase), salt, 32768, 8, 1, 32)
	if err != nil {
		return err
	}
	defer clear(key)
	block, err := aes.NewCipher(key)
	if err != nil {
		return err
	}
	gcm, err := cipher.NewGCM(block)
	if err != nil {
		return err
	}
	seed := priv.Seed()
	ct := gcm.Seal(nil, nonce, seed, []byte("FOXLEDGER-PRIVATE-v1"))
	clear(seed)
	pf := privateFile{1, 32768, 8, 1, base64.StdEncoding.EncodeToString(salt), base64.StdEncoding.EncodeToString(nonce), base64.StdEncoding.EncodeToString(ct)}
	pb, _ := json.Marshal(pf)
	pubf := PublicFile{1, base64.StdEncoding.EncodeToString(pub)}
	pubb, _ := json.Marshal(pubf)
	secPath, pubPath := prefix+".sec", prefix+".pub"
	if err = writeAtomic(secPath, append(pb, '\n'), 0600, false); err != nil {
		return err
	}
	if err = writeAtomic(pubPath, append(pubb, '\n'), 0644, false); err != nil {
		_ = os.Remove(secPath)
		return err
	}
	return nil
}
func ReadPublic(path string) (ed25519.PublicKey, error) {
	var f PublicFile
	if err := strictJSON(path, 65536, &f); err != nil {
		return nil, err
	}
	b, err := base64.StdEncoding.Strict().DecodeString(f.PublicKey)
	if f.Version != 1 || err != nil || len(b) != ed25519.PublicKeySize {
		return nil, ErrInvalid
	}
	return ed25519.PublicKey(b), nil
}
func ReadPrivate(path, passphrase string) (ed25519.PrivateKey, error) {
	var f privateFile
	if err := strictJSON(path, 65536, &f); err != nil {
		return nil, err
	}
	if f.Version != 1 || f.N < 16384 || f.N > 1048576 || f.N&(f.N-1) != 0 || f.R < 1 || f.R > 32 || f.P < 1 || f.P > 16 || uint64(f.N*f.R*128) > 512<<20 {
		return nil, ErrInvalid
	}
	salt, err := base64.StdEncoding.Strict().DecodeString(f.Salt)
	if err != nil || len(salt) != 16 {
		return nil, ErrInvalid
	}
	nonce, err := base64.StdEncoding.Strict().DecodeString(f.Nonce)
	if err != nil || len(nonce) != 12 {
		return nil, ErrInvalid
	}
	ct, err := base64.StdEncoding.Strict().DecodeString(f.Ciphertext)
	if err != nil || len(ct) != ed25519.SeedSize+16 {
		return nil, ErrInvalid
	}
	key, err := scrypt.Key([]byte(passphrase), salt, f.N, f.R, f.P, 32)
	if err != nil {
		return nil, err
	}
	defer clear(key)
	block, err := aes.NewCipher(key)
	if err != nil {
		return nil, err
	}
	gcm, err := cipher.NewGCM(block)
	if err != nil {
		return nil, err
	}
	seed, err := gcm.Open(nil, nonce, ct, []byte("FOXLEDGER-PRIVATE-v1"))
	if err != nil {
		return nil, errors.New("wrong password or modified private key")
	}
	defer clear(seed)
	priv := ed25519.NewKeyFromSeed(seed)
	return priv, nil
}
func SaveProof(path string, v any) error {
	b, err := json.MarshalIndent(v, "", "  ")
	if err != nil {
		return err
	}
	if filepath.Ext(path) == "" {
		return ErrInvalid
	}
	return writeAtomic(path, append(b, '\n'), 0644, false)
}
