% Data pushed by ShapeTraceSphere.cs (render 2: the projector
% sits at the sphere's center, so every ray starts inside it)
% inter = Intersection map
% cosIncImg = Cosine of the incidence angle
% depth = Depth map
% u = U coordinates for all traces
% v = V coordinates for all traces
% x = Ray's origin in world space X-axis
% y = Ray's origin in world space Y-axis
% pos0 = Grid pixel axis 0 locations [m]
% pos1 = Grid pixel axis 1 locations [m]

% close all; % So I can run it from MatLab

%% Saves
save('ShapeTraceSphere2')

%% Displays data
figure;

subplot(2,4,1)
imagesc(pos0,pos1,inter);
axis image; axis xy; colorbar;
title('Intersection')

subplot(2,4,2)
imagesc(pos0,pos1,acos(cosIncImg)*180/pi.*double(inter));
axis image; axis xy; colorbar;
title('Inc. Angle')

subplot(2,4,3)
imagesc(pos0,pos1,depth);
axis image; axis xy; colorbar;
title('Depth')

subplot(2,4,5)
imagesc(pos0,pos1,u);
axis image; axis xy; colorbar;
title('U')

subplot(2,4,6)
imagesc(pos0,pos1,v);
axis image; axis xy; colorbar;
title('V')

subplot(2,4,7)
imagesc(pos0,pos1,x);
axis image; axis xy; colorbar;
title('Ray Origin X')

subplot(2,4,8)
imagesc(pos0,pos1,y);
axis image; axis xy; colorbar;
title('Ray Origin Y')

%% Finishes drawing before control returns to the test
drawnow
