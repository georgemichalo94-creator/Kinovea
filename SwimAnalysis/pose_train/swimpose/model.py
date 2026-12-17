"""The model: a ResNet (pictures of ImageNet) and three transposed convolutions to 18 heatmaps (Xiao et al. 2018, «Simple Baselines
for Human Pose Estimation»): small, plain layers that the DNN of OpenCV in Kinovea runs on the processor."""
import torch
import torch.nn as nn
import torchvision

from .data import K, MEAN, STD


class SwimPose(nn.Module):
    def __init__(self, depth=50, pretrained=True):
        super().__init__()
        if depth == 50:
            weights = torchvision.models.ResNet50_Weights.IMAGENET1K_V2 if pretrained else None
            net = torchvision.models.resnet50(weights=weights)
            channels = 2048
        elif depth == 18:
            weights = torchvision.models.ResNet18_Weights.IMAGENET1K_V1 if pretrained else None
            net = torchvision.models.resnet18(weights=weights)
            channels = 512
        else:
            raise ValueError("depth 18 or 50")
        self.backbone = nn.Sequential(net.conv1, net.bn1, net.relu, net.maxpool, net.layer1, net.layer2, net.layer3, net.layer4)
        layers = []
        for _ in range(3):
            layers += [nn.ConvTranspose2d(channels, 256, 4, stride=2, padding=1, output_padding=0, bias=False),
                       nn.BatchNorm2d(256), nn.ReLU(inplace=True)]
            channels = 256
        self.deconv = nn.Sequential(*layers)
        self.head = nn.Conv2d(256, K, 1)
        for m in self.deconv.modules():
            if isinstance(m, nn.ConvTranspose2d):
                nn.init.normal_(m.weight, std=0.001)
            elif isinstance(m, nn.BatchNorm2d):
                nn.init.ones_(m.weight)
                nn.init.zeros_(m.bias)
        nn.init.normal_(self.head.weight, std=0.001)
        nn.init.zeros_(self.head.bias)
        self.register_buffer("mean", torch.tensor(MEAN).view(1, 3, 1, 1))
        self.register_buffer("std", torch.tensor(STD).view(1, 3, 1, 1))

    def forward(self, x):
        """x: N × 3 × H × W, RGB 0..255 (as the pictures are). Returns N × K × H/4 × W/4 heatmaps."""
        x = (x - self.mean) / self.std
        return self.head(self.deconv(self.backbone(x)))
